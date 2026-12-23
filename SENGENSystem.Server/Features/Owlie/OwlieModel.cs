namespace SENGENSystem.Server.Features.Owlie
{
    /// <summary>
    /// Server settings for Owlie AI, section <c>Owlie</c> in appsettings. The key never reaches the browser:
    /// put it in <c>Owlie:ApiKey</c> (appsettings.Production.json, which is not in git) or in the
    /// <c>ANTHROPIC_API_KEY</c> environment variable.
    /// </summary>
    public sealed class OwlieOptions
    {
        public const string Section = "Owlie";

        public string? ApiKey { get; set; }

        /// <summary>The Claude model Owlie runs on.</summary>
        public string Model { get; set; } = "claude-opus-5-6";

        /// <summary>low, medium or high. Short help answers do well at low, which also keeps replies quick.</summary>
        public string Effort { get; set; } = "low";

        /// <summary>Questions one person may ask in <see cref="QuestionWindowMinutes"/>, so one account cannot run up the bill.</summary>
        public int QuestionsPerWindow { get; set; } = 20;

        public int QuestionWindowMinutes { get; set; } = 10;
    }

    /// <summary>One message of the conversation: the person's question or Owlie's earlier answer.</summary>
    public sealed record OwlieTurn(bool FromPerson, string Text);

    /// <summary>
    /// What Owlie is asked. <paramref name="Guide"/> is the same for everyone (so it can be cached);
    /// <paramref name="Context"/> is this person's role, page and the pages they can open.
    /// </summary>
    public sealed record OwlieQuestion(string Guide, string Context, IReadOnlyList<OwlieTurn> Turns);

    public sealed record OwlieAnswer(string Text, bool Declined = false);

    /// <summary>Owlie could not answer for a reason the person should be told, with the HTTP status to send.</summary>
    public sealed class OwlieUnavailableException(string message, int status) : Exception(message)
    {
        public int Status { get; } = status;
    }

    /// <summary>The AI behind Owlie. Tests swap in a fake, so no test ever calls the real service.</summary>
    public interface IOwlieModel
    {
        /// <summary>Whether the server has a key for the AI service.</summary>
        bool HasKey { get; }

        Task<OwlieAnswer> AskAsync(OwlieQuestion question, CancellationToken ct);
    }
}
