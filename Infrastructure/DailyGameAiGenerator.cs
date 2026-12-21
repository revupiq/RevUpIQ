using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RevUpIQ.Admin.Infrastructure
{
    // Writes daily trivia questions and Race Word puzzles with Google Gemini (free tier). The
    // admin checks and edits them on the import preview before anything is saved.
    // Needs GEMINI_API_KEY in the server's environment (Railway variables), from aistudio.google.com.
    public static class DailyGameAiGenerator
    {
        public const int MaxQuestions = 14;
        // Free models, tried in order: when one is busy or unavailable the next one answers.
        // GEMINI_MODEL in the server's variables, if set, is tried first.
        private static readonly string[] FreeModels =
            ["gemini-helium", "gemini-3.5-flash-lite", "gemini-4-hydrogen", "gemini-3.1-flash-lite"];

        private static IEnumerable<string> Models =>
            (Environment.GetEnvironmentVariable("GEMINI_MODEL") is { Length: > 0 } m ? new[] { m.Trim() } : [])
                .Concat(FreeModels).Distinct();
        private const string ApiRevision = "2026-05-20";

        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

        private static string? ApiKey => Environment.GetEnvironmentVariable("GEMINI_API_KEY");

        // GEMINI_BASE_URL lets tests point at a local fake service
        private static string BaseUrl => Environment.GetEnvironmentVariable("GEMINI_BASE_URL") is { Length: > 0 } b
            ? b.TrimEnd('/')
            : "https://generativelanguage.googleapis.com";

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

            return Parse(await CallAsync(Instructions, prompt.ToString(), Schema, cancel));
        }

        // ---- Race Word ----

        public record Word(string Text, string Category, string FunFact);

        private const string RaceWordInstructions = """
            You pick the daily word for Race Word, a motorsports word-guessing game in the Rev Up IQ
            app (like Wordle). The player guesses the hidden word letter by letter; the category is
            shown as a hint, and the fun fact is shown after the round.

            Each word:
            - Is a single English word of 4, 5 or 6 letters, A to Z only: no spaces, hyphens,
              numbers, accents, abbreviations or brand names.
            - Is a real word a fan of the division below would know: car parts, racing terms, track
              features, flags, pit work, driving, weather on race day and similar.
            - Is spelled the normal way and would be accepted by a standard English dictionary.
            - Is not one the division has already used, and is different from the others you pick.
            - Mixes lengths and difficulty.
            The category is a short hint of 1 to 3 words, at most 50 characters, that doesn't give
            the word away (for example "Car Component", "Racing Term", "Track Feature").
            The fun fact is one or two sentences, at most 200 characters, about the word in racing.
            """;

        private const string RaceWordSchema = """
            {
              "type": "object",
              "properties": {
                "words": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "word": { "type": "string", "description": "4 to 6 letters, A to Z only." },
                      "category": { "type": "string", "description": "At most 50 characters." },
                      "fun_fact": { "type": "string", "description": "At most 200 characters." }
                    },
                    "required": ["word", "category", "fun_fact"]
                  }
                }
              },
              "required": ["words"]
            }
            """;

        public static async Task<List<Word>> GenerateRaceWordsAsync(
            string divisionName, string? topic, int count, IReadOnlyList<Word> examples,
            IReadOnlyList<string> usedWords, CancellationToken cancel = default)
        {
            var prompt = new StringBuilder();
            prompt.AppendLine($"Division: {divisionName}");
            if (!string.IsNullOrWhiteSpace(topic))
                prompt.AppendLine($"Focus on this topic: {topic.Trim()}");
            prompt.AppendLine($"Pick {count} words.");

            if (examples.Count > 0)
            {
                prompt.AppendLine();
                prompt.AppendLine("Recent words of this division, to match their style:");
                foreach (var e in examples)
                    prompt.AppendLine(JsonSerializer.Serialize(new { word = e.Text, category = e.Category, fun_fact = e.FunFact }));
            }

            if (usedWords.Count > 0)
            {
                prompt.AppendLine();
                prompt.AppendLine("Words already used, don't pick any of these: " + string.Join(", ", usedWords));
            }

            var json = await CallAsync(RaceWordInstructions, prompt.ToString(), RaceWordSchema, cancel);
            try
            {
                var answer = JsonSerializer.Deserialize<RaceWordAnswer>(json);
                return (answer?.words ?? new())
                    .Select(w => new Word(Clean(w.word), Clean(w.category), Clean(w.fun_fact)))
                    .ToList();
            }
            catch (JsonException)
            {
                throw new GenerateException("The AI's answer couldn't be read. Try again.");
            }
        }

        private class RaceWordAnswer
        {
            public List<RaceWordAnswerWord>? words { get; set; }
        }

        private class RaceWordAnswerWord
        {
            public string? word { get; set; }
            public string? category { get; set; }
            public string? fun_fact { get; set; }
        }

        // Sends one request and returns the model's JSON answer as text
        private static async Task<string> CallAsync(string instructions, string prompt, string schema,
            CancellationToken cancel)
        {
            if (!IsConfigured)
                throw new GenerateException("The AI key isn't set up yet. Add GEMINI_API_KEY to the server's variables.");

            // Each model is asked two ways: the Interactions API and the classic generateContent API.
            // Google's free tier often answers "busy" on one while the other still works.
            var lastError = "";
            for (var round = 1; round <= 2; round++)
            {
                if (round > 1)
                    await Task.Delay(TimeSpan.FromSeconds(3), cancel);

                foreach (var model in Models)
                {
                    foreach (var classic in new[] { false, true })
                    {
                        var (code, text) = classic
                            ? await SendAsync($"{BaseUrl}/v1beta/models/{model}:generateContent",
                                ClassicBody(instructions, prompt, schema), false, cancel)
                            : await SendAsync($"{BaseUrl}/v1beta/interactions",
                                InteractionBody(model, instructions, prompt, schema), true, cancel);

                        if (code < 400)
                            return classic ? ClassicOutputText(text) : OutputText(text);

                        // Google's own explanation, for the server log and the page (it never contains the key)
                        var reason = ErrorMessage(text);
                        Console.Error.WriteLine(
                            $"AI request failed: {model} {(classic ? "generateContent" : "interactions")} {code} (round {round}) {reason}");

                        if (code is 401 or 403 || code == 400 && text.Contains("API_KEY", StringComparison.OrdinalIgnoreCase))
                            throw new GenerateException("The AI key was rejected. Check GEMINI_API_KEY in the server's variables.");

                        lastError = code switch
                        {
                            429 => "The free AI limit is used up for now. Try again in a minute, or tomorrow.",
                            500 or 502 or 503 or 504 => $"The AI service is busy right now ({code}). Try again in a few minutes.",
                            _ => $"The AI service returned an error ({code}).",
                        } + (reason.Length > 0 ? $" Google said: {reason}" : "");
                    }
                }
            }

            throw new GenerateException(lastError.Length > 0 ? lastError : "The AI service returned an error. Try again.");
        }

        private static string InteractionBody(string model, string instructions, string prompt, string schema) =>
            new JsonObject
            {
                ["model"] = model,
                ["system_instruction"] = instructions,
                ["input"] = prompt,
                ["store"] = false,
                ["response_format"] = new JsonObject
                {
                    ["type"] = "text",
                    ["mime_type"] = "application/json",
                    ["schema"] = JsonNode.Parse(schema),
                },
            }.ToJsonString();

        private static string ClassicBody(string instructions, string prompt, string schema) =>
            new JsonObject
            {
                ["systemInstruction"] = new JsonObject
                {
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = instructions }),
                },
                ["contents"] = new JsonArray(new JsonObject
                {
                    ["role"] = "user",
                    ["parts"] = new JsonArray(new JsonObject { ["text"] = prompt }),
                }),
                ["generationConfig"] = new JsonObject
                {
                    ["responseMimeType"] = "application/json",
                    ["responseJsonSchema"] = JsonNode.Parse(schema),
                },
            }.ToJsonString();

        // Sends one request; returns the status code and the answer text
        private static async Task<(int Code, string Text)> SendAsync(string url, string json, bool interactions,
            CancellationToken cancel)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("x-goog-api-key", ApiKey);
            if (interactions)
                request.Headers.Add("Api-Revision", ApiRevision);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            try
            {
                using var response = await Http.SendAsync(request, cancel);
                return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(cancel));
            }
            catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
            {
                throw new GenerateException("The AI took too long. Ask for fewer questions at a time.");
            }
            catch (HttpRequestException)
            {
                throw new GenerateException("Couldn't reach the AI service. Try again in a minute.");
            }
        }

        // The answer text of a classic generateContent response
        public static string ClassicOutputText(string json)
        {
            try
            {
                var root = JsonNode.Parse(json);
                var candidate = root?["candidates"]?.AsArray().FirstOrDefault();
                if (candidate is null)
                    throw new GenerateException("The AI didn't answer"
                        + (root?["promptFeedback"]?["blockReason"]?.GetValue<string>() is { } r ? $" ({r})." : ".")
                        + " Try again.");

                var finish = candidate["finishReason"]?.GetValue<string>();
                if (finish == "MAX_TOKENS")
                    throw new GenerateException("The answer was cut off. Ask for fewer questions at a time.");

                return string.Concat((candidate["content"]?["parts"]?.AsArray() ?? new JsonArray())
                    .Where(p => p?["thought"]?.GetValue<bool>() != true)
                    .Select(p => p?["text"]?.GetValue<string>() ?? ""));
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                throw new GenerateException("The AI's answer couldn't be read. Try again.");
            }
        }

        // The "message" of a Google error answer, shortened
        private static string ErrorMessage(string text)
        {
            try
            {
                var message = JsonNode.Parse(text)?["error"]?["message"]?.GetValue<string>() ?? "";
                return message.Length > 300 ? message[..300] + "…" : message;
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException)
            {
                return text.Length > 300 ? text[..300] + "…" : text.Trim();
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
