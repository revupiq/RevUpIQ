namespace RevUpIQ.Admin.Models.Analytics;

// The Analytics page: daily participation for one game day or a range of them
public class AnalyticsViewModel
{
    public DateTime From { get; set; }
    public DateTime To { get; set; }

    // "today", "yesterday", "7d", "30d", "month" or "custom"
    public string Preset { get; set; } = "today";

    public int Users { get; set; }
    public int CompletedAll { get; set; }
    public int Plays { get; set; }

    public List<DivisionParticipation> Divisions { get; set; } = new();
    public List<DayParticipation> Days { get; set; } = new();

    // Set when the numbers couldn't be loaded
    public string? Error { get; set; }

    public int DayCount => (To - From).Days + 1;
    public bool IsRange => DayCount > 1;
}

public class DivisionParticipation
{
    public int DivisionId { get; set; }
    public string Name { get; set; } = "";
    public string? LogoUrl { get; set; }
    public int Users { get; set; }
    public int CompletedAll { get; set; }
    public GameCounts Played { get; set; } = new();
    public GameCounts Finished { get; set; } = new();
}

public class GameCounts
{
    public int Trivia { get; set; }
    public int PhotoGuess { get; set; }
    public int RaceWord { get; set; }

    public int this[string game] => game switch
    {
        "trivia" => Trivia,
        "photoGuess" => PhotoGuess,
        _ => RaceWord
    };
}

public record DayParticipation(DateTime Day, int Users, int CompletedAll);
