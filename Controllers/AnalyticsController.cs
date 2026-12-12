using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using RevUpIQ.Admin.Infrastructure;
using RevUpIQ.Admin.Models.Analytics;
using RevUpIQ.Admin.Models.Division;

namespace RevUpIQ.Admin.Controllers
{
    // Daily participation: who played, per division and per game, for one game
    // day or a range. The numbers come from admin_daily_participation
    // (supabase/migrations/202612100001_admin_daily_participation.sql).
    public class AnalyticsController : Controller
    {
        private const int MaxDays = 366;
        private readonly Supabase.Client _supabase;

        public AnalyticsController(Supabase.Client supabase)
        {
            _supabase = supabase;
        }

        // preset: today, yesterday, 7d, 30d or month; or from/to (yyyy-MM-dd) for
        // one day or a range. Game days end at midnight UTC-7, like the app's.
        public async Task<IActionResult> Index(string? preset, string? from, string? to)
        {
            var today = DisplayTime.Today;
            var vm = new AnalyticsViewModel();

            if (TryDate(from, out var f) || TryDate(to, out _))
            {
                if (!TryDate(from, out f)) f = TryDate(to, out var t0) ? t0 : today;
                if (!TryDate(to, out var t)) t = f;
                if (t < f) (f, t) = (t, f);
                if (t > today) t = today;
                if (f > today) f = today;
                if ((t - f).Days + 1 > MaxDays) f = t.AddDays(-(MaxDays - 1));
                vm.From = f;
                vm.To = t;
                vm.Preset = "custom";
            }
            else
            {
                vm.Preset = preset is "yesterday" or "7d" or "30d" or "month" ? preset : "today";
                (vm.From, vm.To) = vm.Preset switch
                {
                    "yesterday" => (today.AddDays(-1), today.AddDays(-1)),
                    "7d" => (today.AddDays(-6), today),
                    "30d" => (today.AddDays(-29), today),
                    "month" => (new DateTime(today.Year, today.Month, 1), today),
                    _ => (today, today)
                };
            }

            try
            {
                var response = await _supabase.Rpc("admin_daily_participation", new Dictionary<string, object>
                {
                    ["p_from"] = vm.From.ToString("yyyy-MM-dd"),
                    ["p_to"] = vm.To.ToString("yyyy-MM-dd")
                });

                var divisions = (await _supabase.From<DivisionDto>()
                        .Select("id,name,logo_url,sort_index,is_active,is_pass")
                        .Get())
                    .Models.ToDictionary(d => d.Id);

                Fill(vm, response.Content, divisions);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Analytics failed: {ex.Message}");
                vm.Error = ex.Message.Contains("PGRST202")
                    ? "Analytics needs supabase/migrations/202612100001_admin_daily_participation.sql applied first."
                    : "The numbers couldn't be loaded. Try again in a minute.";
            }

            return View(vm);
        }

        private static bool TryDate(string? value, out DateTime date) =>
            DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

        private static void Fill(AnalyticsViewModel vm, string? json, Dictionary<int, DivisionDto> divisions)
        {
            if (string.IsNullOrWhiteSpace(json)) return;
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            static int Int(JsonElement e, string name) =>
                e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;

            static GameCounts Games(JsonElement e, string name) =>
                e.TryGetProperty(name, out var g) && g.ValueKind == JsonValueKind.Object
                    ? new GameCounts { Trivia = Int(g, "trivia"), PhotoGuess = Int(g, "photoGuess"), RaceWord = Int(g, "raceWord") }
                    : new GameCounts();

            vm.Users = Int(root, "users");
            vm.CompletedAll = Int(root, "completed_all");
            vm.Plays = Int(root, "plays");

            if (root.TryGetProperty("divisions", out var divs) && divs.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in divs.EnumerateArray())
                {
                    var id = Int(d, "division_id");
                    var division = divisions.GetValueOrDefault(id);
                    vm.Divisions.Add(new DivisionParticipation
                    {
                        DivisionId = id,
                        Name = division?.Name ?? $"Division #{id}",
                        LogoUrl = division?.LogoUrl,
                        Users = Int(d, "users"),
                        CompletedAll = Int(d, "completed_all"),
                        Played = Games(d, "games"),
                        Finished = Games(d, "finished")
                    });
                }
            }

            if (root.TryGetProperty("days", out var days) && days.ValueKind == JsonValueKind.Array)
            {
                foreach (var d in days.EnumerateArray())
                {
                    if (d.TryGetProperty("day", out var day) && TryDate(day.GetString(), out var date))
                        vm.Days.Add(new DayParticipation(date, Int(d, "users"), Int(d, "completed_all")));
                }
            }
        }
    }
}
