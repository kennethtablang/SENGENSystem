using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;
using Microsoft.Extensions.Options;

namespace SENGENSystem.Server.Features.Owlie
{
    /// <summary>
    /// Owlie on Claude, through the official Anthropic SDK. One request per question, carrying the whole
    /// conversation (the server keeps none of it). The guide is marked for caching, so repeat questions
    /// pay for it once every few minutes rather than every time.
    /// </summary>
    public sealed class ClaudeOwlieModel(IOptions<OwlieOptions> options, ILogger<ClaudeOwlieModel> log) : IOwlieModel
    {
        private const string FallbackBeta = "server-side-fallback-2026-07-01";

        private readonly OwlieOptions settings = options.Value;

        private AnthropicClient? client;

        private string? Key => !string.IsNullOrWhiteSpace(settings.ApiKey) ? settings.ApiKey.Trim() : null;

        public bool HasKey => Key is not null
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"))
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN"));

        // With no key in appsettings the SDK finds its own: ANTHROPIC_API_KEY, or a developer's `ant auth login`.
        private AnthropicClient Client => client ??= Key is { } key ? new AnthropicClient { ApiKey = key } : new AnthropicClient();

        public async Task<OwlieAnswer> AskAsync(OwlieQuestion question, CancellationToken ct)
        {
            var parameters = new MessageCreateParams
            {
                Model = settings.Model,
                MaxTokens = 8000,
                // A declined question is answered by a fallback model where the API has one for it.
                Betas = [FallbackBeta],
                Fallbacks = new Default(),
                OutputConfig = new BetaOutputConfig { Effort = EffortOf(settings.Effort) },
                System = new List<BetaTextBlockParam>
                {
                    new() { Text = question.Guide, CacheControl = new BetaCacheControlEphemeral() },
                    new() { Text = question.Context }
                },
                Messages = question.Turns.Select(t => t.FromPerson
                    ? (BetaMessageParam)new BetaUserMessageParam { Content = t.Text }
                    : new BetaAssistantMessageParam { Content = t.Text }).ToList()
            };

            BetaMessage reply;
            try
            {
                reply = await Client.Beta.Messages.Create(parameters, ct);
            }
            catch (AnthropicRateLimitException ex)
            {
                log.LogWarning(ex, "Owlie: the AI service is rate limiting this server.");
                throw new OwlieUnavailableException("Owlie is answering a lot of questions right now. Try again in a minute.", StatusCodes.Status503ServiceUnavailable);
            }
            catch (Anthropic4xxException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
            {
                log.LogError(ex, "Owlie: the AI service refused the server's credentials (key found: {HasKey}).", HasKey);
                throw new OwlieUnavailableException(HasKey
                    ? "Owlie isn't set up correctly on the server. Let the Super Admin know."
                    : "Owlie isn't set up on this server yet. Let the Super Admin know.", StatusCodes.Status503ServiceUnavailable);
            }
            catch (AnthropicApiException ex)
            {
                log.LogError(ex, "Owlie: the AI service returned an error.");
                throw new OwlieUnavailableException("Owlie couldn't answer just now. Try again in a moment.", StatusCodes.Status502BadGateway);
            }
            catch (AnthropicException ex)
            {
                // No credentials at all, or the service could not be reached.
                log.LogError(ex, "Owlie: could not reach the AI service.");
                throw new OwlieUnavailableException(HasKey
                    ? "Owlie couldn't reach its AI service. Try again in a moment."
                    : "Owlie isn't set up on this server yet. Let the Super Admin know.", StatusCodes.Status503ServiceUnavailable);
            }

            log.LogInformation("Owlie answered: {Input} in ({CacheRead} from cache), {Output} out, stop {Stop}.",
                reply.Usage.InputTokens, reply.Usage.CacheReadInputTokens, reply.Usage.OutputTokens, reply.StopReason?.Raw());

            if (reply.StopReason?.Raw() == "refusal")
            {
                return new OwlieAnswer("I can't help with that one. Ask me about using SEN-GEN, like enlisting, documents or your schedule.", Declined: true);
            }
            var text = string.Join("\n\n", reply.Content.Select(b => b.TryPickText(out var t) ? t.Text : null).Where(t => !string.IsNullOrWhiteSpace(t))).Trim();
            return new OwlieAnswer(text.Length > 0 ? text : "Sorry, I don't have an answer for that. Try asking it another way, or open Help.");
        }

        private static Effort EffortOf(string? value) => value?.Trim().ToLowerInvariant() switch
        {
            "medium" => Effort.Medium,
            "high" => Effort.High,
            _ => Effort.Low
        };
    }
}
