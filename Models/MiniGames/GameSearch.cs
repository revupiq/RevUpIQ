using RevUpIQ.Admin.Models.Division;

namespace RevUpIQ.Admin.Models.MiniGames;

// Search Games page: daily questions whose question or answers contain a word
public class GameSearchViewModel
{
    public string Query { get; set; } = "";
    public int? DivisionId { get; set; }
    public GameModeType? Game { get; set; }          // null = every game
    public List<DivisionDto> Divisions { get; set; } = new();
    public List<GameSearchResult> Results { get; set; } = new();
    public bool Searched { get; set; }
    public bool Truncated { get; set; }               // more matches than shown
    public string? Error { get; set; }
}

public class GameSearchResult
{
    public GameModeType Game { get; set; }
    public long Id { get; set; }
    public int DivisionId { get; set; }
    public string DivisionName { get; set; } = "";
    public DateTime Date { get; set; }
    public string Question { get; set; } = "";        // RaceWord: the word
    public string? Correct { get; set; }              // RaceWord: the category
    public List<string> OtherAnswers { get; set; } = new();
}
