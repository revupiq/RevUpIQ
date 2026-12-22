using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace RevUpIQ.Admin.Infrastructure
{
    // Finds questions, answers and fun facts that repeat what a division already has, also when
    // they are reworded. It compares the words, so it can miss a repeat or flag one that is
    // fine: callers show a warning and leave the choice to the admin.
    public static class RepeatCheck
    {
        // The same correct answer within this many days gets a warning
        public const int AnswerDays = 30;

        private const double SameQuestion = 0.7;
        private const double SameQuestionOtherAnswer = 0.8;   // stricter when the answers differ
        private const double SameFact = 0.6;

        // Words that say nothing about what is being asked
        private static readonly HashSet<string> Ignored = new((
            "a an the of in on at to for by with from and or is was were are be been has have had did do does " +
            "what which who whom whose when where how that this these those it its as his her their he she they " +
            "you your many than into during one after name named called known").Split(' '));

        public sealed class Item
        {
            public DateTime Date { get; }
            public string Question { get; }
            public string Answer { get; }
            internal string AnswerKey { get; }
            internal HashSet<string> QuestionWords { get; }
            internal HashSet<string> AllWords { get; }   // question and answer, for a question turned around
            internal HashSet<string> FactWords { get; }

            public Item(DateTime date, string? question, string? answer, string? funFact)
            {
                Date = date.Date;
                Question = (question ?? "").Trim();
                Answer = (answer ?? "").Trim();
                AnswerKey = Key(Answer);
                QuestionWords = Words(Question);
                AllWords = Words(Question + " " + Answer);
                FactWords = Words(funFact ?? "");
            }
        }

        // The text without case, accents and punctuation, to compare names: "Hudson O'Neal" and "Hudson Oneal"
        public static string Key(string text) => string.Join(' ', Tokens(text));

        // What the item repeats, as text for the admin; null when nothing does
        public static string? Note(Item item, IReadOnlyCollection<Item> others, int answerDays = AnswerDays)
        {
            var notes = new List<string>();

            var question = others.FirstOrDefault(o => IsSameQuestion(item, o));
            if (question != null)
                notes.Add($"Looks like the question on {Day(question.Date)}: \"{Shorten(question.Question)}\"");

            var answer = item.AnswerKey.Length == 0 ? null : others
                .Where(o => o.AnswerKey == item.AnswerKey && Math.Abs((o.Date - item.Date).Days) <= answerDays)
                .MinBy(o => Math.Abs((o.Date - item.Date).Days));
            if (answer != null && answer != question)
                notes.Add($"\"{answer.Answer}\" is also the answer on {Day(answer.Date)}.");

            var fact = others.FirstOrDefault(o => IsSameFact(item, o));
            if (fact != null)
                notes.Add($"The fun fact looks like the one on {Day(fact.Date)}.");

            return notes.Count == 0 ? null : string.Join(" ", notes);
        }

        private static bool IsSameQuestion(Item a, Item b)
        {
            var sameAnswer = a.AnswerKey.Length > 0 && a.AnswerKey == b.AnswerKey;

            // "Who is this driver?" is asked for many photos: only the answer tells them apart
            if (!sameAnswer && Math.Min(a.QuestionWords.Count, b.QuestionWords.Count) < 3)
                return false;

            // "Who won it in 2021?" and "Who won it in 2022?" are two questions. A year in only one
            // of them is the same question only if the answer is the same too.
            if (!SameYears(a.QuestionWords, b.QuestionWords, sameAnswer))
                return SameYears(a.AllWords, b.AllWords, false) && Overlap(a.AllWords, b.AllWords) >= SameQuestion;

            return Overlap(a.QuestionWords, b.QuestionWords) >= (sameAnswer ? SameQuestion : SameQuestionOtherAnswer)
                   || Overlap(a.AllWords, b.AllWords) >= SameQuestion;
        }

        private static bool IsSameFact(Item a, Item b) =>
            SameYears(a.FactWords, b.FactWords, true) && Overlap(a.FactWords, b.FactWords) >= SameFact;

        private static bool SameYears(HashSet<string> a, HashSet<string> b, bool allowMissing)
        {
            var x = a.Where(IsYear).ToHashSet();
            var y = b.Where(IsYear).ToHashSet();
            return x.SetEquals(y) || allowMissing && (x.Count == 0 || y.Count == 0);
        }

        private static bool IsYear(string word) =>
            word.Length == 4 && word.All(char.IsAsciiDigit) && (word.StartsWith("19") || word.StartsWith("20"));

        // How much of the two texts is the same words: 0 (none) to 1 (all)
        private static double Overlap(HashSet<string> a, HashSet<string> b) =>
            a.Count == 0 || b.Count == 0 ? 0 : 2.0 * a.Count(b.Contains) / (a.Count + b.Count);

        private static HashSet<string> Words(string text) =>
            Tokens(text).Where(w => !Ignored.Contains(w)).ToHashSet();

        // Lowercase words without accents, apostrophes or a plural s
        private static IEnumerable<string> Tokens(string text)
        {
            var plain = string.Concat(text.ToLowerInvariant().Normalize(NormalizationForm.FormD)
                .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
            plain = Regex.Replace(plain, @"['’]s\b|['’]", "");
            return Regex.Matches(plain, "[a-z0-9]+").Select(m => m.Value)
                .Select(w => w.Length > 4 && w.EndsWith('s') && !w.EndsWith("ss") ? w[..^1] : w);
        }

        private static string Day(DateTime date) => date.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);

        private static string Shorten(string text) => text.Length > 120 ? text[..120] + "…" : text;
    }
}
