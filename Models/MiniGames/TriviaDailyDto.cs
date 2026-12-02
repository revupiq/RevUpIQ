using Supabase.Postgrest.Attributes;
using Supabase.Postgrest.Models;

[Table("trivia_daily")]
public class TriviaDailyDto : BaseModel
{
    [PrimaryKey("id")]
    public long Id { get; set; }

    [Column("division_id")]
    public long DivisionId { get; set; }

    [Column("game_date")]
    public DateTime GameDate { get; set; }

    [Column("question")]
    public string Question { get; set; } = string.Empty;

    // Fixed order of the answers, positions into [real_answer, answer1, answer2,
    // answer3]; null = shuffled each play. Written only by SetAnswerOrder.
    [Column("answer_order", ignoreOnInsert: true, ignoreOnUpdate: true)]
    public short[]? AnswerOrder { get; set; }

    [Column("real_answer")]
    public string RealAnswer { get; set; } = string.Empty;

    [Column("answer1")]
    public string Answer1 { get; set; } = string.Empty;

    [Column("answer2")]
    public string Answer2 { get; set; } = string.Empty;

    [Column("answer3")]
    public string Answer3 { get; set; } = string.Empty;

    // Shown under the correct answer on the app's win and lose screens; null when there's none
    [Column("fun_fact")]
    public string? FunFact { get; set; }
}
