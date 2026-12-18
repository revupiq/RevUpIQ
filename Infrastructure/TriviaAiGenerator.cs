using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RevUpIQ.Admin.Infrastructure
{
    // Writes trivia questions with Google Gemini (free tier). The admin checks and edits them
    // on the import preview before anything is saved.
    // Needs GEMINI_API_KEY in the server's environment (Railway variables), from aistudio.google.com.
    public static class TriviaAiGenerator
    {
        public const int MaxQuestions = 14;
        private const string Model = "gemini-4-hydrogen";
        private const string Endpoint = "https://generativelanguage.googleapis.com/v1beta/interactions";
        private const string ApiRevision = "2026-05-20";

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

        private static string? ApiKey => Environment.GetEnvironmentVariable("GEMINI_API_KEY");

        // Lets tests point at a local fake service
        private static string Url => Environment.GetEnvironmentVariable("GEMINI_BASE_URL") is { Length: > 0 } b
            ? b.TrimEnd('/') + "/v1beta/interactions"
            : Endpoint;

        public static bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

        public record Question(string Text, string Correct, string Wrong1, string Wrong2, string Wrong3, string FunFact);

        // A question the division already has, shown to the model as a style example
        public record Example(string Question, string Correct, string Wrong1, string Wrong2, string Wrong3, string? FunFact);

        public class GenerateException(string message) : Exception(message);

        private const string Instructions = """
            You write daily trivia questions for Rev Up IQ, a motorsports quiz app. Each day the
            player sees one multiple-choice question with four answers, then a short fun fact.

            Accuracy matters more than anything: a wrong "correct answer" is published to every
            player. Only use facts you are sure of, and skip anything you are unsure about.

            Each question:
            - Is about the division named below (its series, drivers, teams, tracks, cars, history).
            - Has exactly one correct answer; the three wrong answers are believable for a fan of
              the division but clearly wrong once you know the fact. All four answers are short,
              about the same length and style, and different from each other.
            - Does not depend on the date it is played ("this season", "last week"), since the
              admin may schedule it weeks ahead. Use years instead.
            - Is not a repeat or a close rewording of a question the division already has.
            - Mixes difficulty: mostly ones a regular fan can get, a few harder ones.
            The fun fact is one or two sentences, at most 200 characters, and adds something
            the question didn't say.
            """;

        public static async Task<List<Question>> GenerateAsync(
            string divisionName, string? topic, int count,
            IReadOnlyList<Example> examples, IReadOnlyList<string> existingQuestions,
            CancellationToken cancel = default)
        {
            if (!IsConfigured)
                throw new GenerateException("The AI key isn't set up yet. Add GEMINI_API_KEY to the server's variables.");

            var prompt = new StringBuilder();
            prompt.AppendLine($"Division: {divisionName}");
            if (!string.IsNullOrWhiteSpace(topic))
                prompt.AppendLine($"Focus on this topic: {topic.Trim()}");
            prompt.AppendLine($"Write {count} questions.");

            if (examples.Count > 0)
            {
                prompt.AppendLine();
                prompt.AppendLine("Questions this division already has, to match their style and level:");
                foreach (var e in examples)
                    prompt.AppendLine(JsonSerializer.Serialize(e));
            }

            if (existingQuestions.Count > 0)
            {
                prompt.AppendLine();
                prompt.AppendLine("Don't repeat any of these existing questions:");
                foreach (var q in existingQuestions)
                    prompt.AppendLine("- " + q);
            }

            var body = new JsonObject
            {
                ["model"] = Model,
                ["system_instruction"] = Instructions,
                ["input"] = prompt.ToString(),
                ["store"] = false,
                ["response_format"] = new JsonObject
                {
                    ["type"] = "text",
                    ["mime_type"] = "application/json",
                    ["schema"] = JsonNode.Parse(Schema),
                },
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, Url)
            {
                Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("x-goog-api-key", ApiKey);
            request.Headers.Add("Api-Revision", ApiRevision);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            HttpResponseMessage response;
            try
            {
                response = await Http.SendAsync(request, cancel);
            }
            catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new GenerateException("The AI took too long. Ask for fewer questions at a time.");
            }
            catch (HttpRequestException)
            {
                throw new GenerateException("Couldn't reach the AI service. Try again in a minute.");
            }

            using (response)
            {
                var text = await response.Content.ReadAsStringAsync(cancel);
                switch ((int)response.StatusCode)
                {
                    case 400 when text.Contains("API_KEY", StringComparison.OrdinalIgnoreCase):
                    case 401 or 403:
                        throw new GenerateException("The AI key was rejected. Check GEMINI_API_KEY in the server's variables.");
                    case 429:
                        throw new GenerateException("The free AI limit is used up for now. Try again in a minute, or tomorrow.");
                    case >= 400:
                        throw new GenerateException($"The AI service returned an error ({(int)response.StatusCode}). Try again.");
                }

                return Parse(OutputText(text));
            }
        }

        // The text of the final model output in an Interaction response
        public static string OutputText(string interactionJson)
        {
            try
            {
                var root = JsonNode.Parse(interactionJson);
                var status = root?["status"]?.GetValue<string>();
                if (status is not null and not "completed")
                    throw new GenerateException(status == "incomplete"
                        ? "The answer was cut off. Ask for fewer questions at a time."
                        : $"The AI didn't finish ({status}). Try again.");

                var output = root?["steps"]?.AsArray()
                    .LastOrDefault(s => s?["type"]?.GetValue<string>() == "model_output");
                return string.Concat((output?["content"]?.AsArray() ?? new JsonArray())
                    .Where(c => c?["type"]?.GetValue<string>() == "text")
                    .Select(c => c?["text"]?.GetValue<string>() ?? ""));
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                throw new GenerateException("The AI's answer couldn't be read. Try again.");
            }
        }

        // The model's JSON answer as questions; throws when it can't be read
        public static List<Question> Parse(string json)
        {
            try
            {
                var answer = JsonSerializer.Deserialize<Answer>(json);
                return (answer?.questions ?? new())
                    .Select(q => new Question(
                        Clean(q.question), Clean(q.correct_answer),
                        Clean(q.wrong_answer_1), Clean(q.wrong_answer_2), Clean(q.wrong_answer_3),
                        Clean(q.fun_fact)))
                    .ToList();
            }
            catch (JsonException)
            {
                throw new GenerateException("The AI's answer couldn't be read. Try again.");
            }
        }

        private static string Clean(string? s) => (s ?? "").Trim();

        // The shape the model must answer in
        private const string Schema = """
            {
              "type": "object",
              "properties": {
                "questions": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "question": { "type": "string" },
                      "correct_answer": { "type": "string" },
                      "wrong_answer_1": { "type": "string" },
                      "wrong_answer_2": { "type": "string" },
                      "wrong_answer_3": { "type": "string" },
                      "fun_fact": { "type": "string", "description": "At most 200 characters." }
                    },
                    "required": ["question", "correct_answer", "wrong_answer_1", "wrong_answer_2", "wrong_answer_3", "fun_fact"]
                  }
                }
              },
              "required": ["questions"]
            }
            """;

        private class Answer
        {
            public List<AnswerQuestion>? questions { get; set; }
        }

        private class AnswerQuestion
        {
            public string? question { get; set; }
            public string? correct_answer { get; set; }
            public string? wrong_answer_1 { get; set; }
            public string? wrong_answer_2 { get; set; }
            public string? wrong_answer_3 { get; set; }
            public string? fun_fact { get; set; }
        }
    }
}
