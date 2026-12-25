using System.Net;
using System.Runtime.CompilerServices;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;
using Microsoft.Extensions.Options;

namespace SENGENSystem.Server.Features.Owlie
{
    /// <summary>
    /// Owlie on Claude, through the official Anthropic SDK. One streamed request per question, carrying the
    /// whole conversation (the server keeps none of it), so the reply shows while it is written. The guide
    /// is marked for caching, so repeat questions pay for it once every few minutes rather than every time.
    /// </summary>
    public sealed class ClaudeOwlieModel(IOptions<OwlieOptions> options, ILogger<ClaudeOwlieModel> log) : IOwlieModel
    {
        private const string FallbackBeta = "server-side-fallback-2026-07-01";

        public const string DeclinedText = "I can't help with that one. Ask me about using SEN-GEN, like enlisting, documents or your schedule.";

        private readonly OwlieOptions settings = options.Value;

        private AnthropicClient? client;

        private string? Key => !string.IsNullOrWhiteSpace(settings.ApiKey) ? settings.ApiKey.Trim() : null;

        public bool HasKey => Key is not null
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY"))
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ANTHROPIC_AUTH_TOKEN"))
            || SignInFound();

        /// <summary>
        /// A developer's `ant auth login` on this computer, which the SDK uses when no key is set. Only whether
        /// the credentials folder holds a profile is looked at; the file itself is never read here.
        /// </summary>
        private static bool SignInFound()
        {
            try
            {
                var dir = Environment.GetEnvironmentVariable("ANTHROPIC_CONFIG_DIR") is { Length: > 0 } custom ? custom
                    : OperatingSystem.IsWindows()
                        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Anthropic")
                        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config", "anthropic");
                var credentials = Path.Combine(dir, "credentials");
                return Directory.Exists(credentials) && Directory.EnumerateFiles(credentials, "*.json").Any();
            }
            catch (Exception)
            {
                return false;
            }
        }

        // With no key in appsettings the SDK finds its own: ANTHROPIC_API_KEY, or a developer's `ant auth login`.
        // Setting ApiKey at all, even to null, would stop it reading the sign-in, so it is set only when there is one.
        private AnthropicClient Client => client ??= Key is { } key ? new AnthropicClient { ApiKey = key } : new AnthropicClient();

        public async IAsyncEnumerable<OwlieChunk> StreamAsync(OwlieQuestion question, [EnumeratorCancellation] CancellationToken ct)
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

            var aggregator = new BetaMessageContentAggregator();
            IAsyncEnumerator<BetaRawMessageStreamEvent>? events = null;
            try
            {
                while (true)
                {
                    BetaRawMessageStreamEvent current;
                    try
                    {
                        events ??= Client.Beta.Messages.CreateStreaming(parameters, ct).CollectAsync(aggregator).GetAsyncEnumerator(ct);
                        if (!await events.MoveNextAsync()) break;
                        current = events.Current;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        throw Unavailable(ex);
                    }
                    if (current.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var text) && text.Text.Length > 0)
                    {
                        yield return new OwlieChunk(text.Text);
                    }
                }
            }
            finally
            {
                if (events is not null) await events.DisposeAsync();
            }

            var reply = aggregator.Message();
            log.LogInformation("Owlie answered: {Input} in ({CacheRead} from cache), {Output} out, stop {Stop}.",
                reply.Usage.InputTokens, reply.Usage.CacheReadInputTokens, reply.Usage.OutputTokens, reply.StopReason?.Raw());

            // Declined, before any text or partway (a partial answer is thrown away).
            if (reply.StopReason?.Raw() == "refusal")
            {
                yield return new OwlieChunk(null, new OwlieAnswer(DeclinedText, Declined: true));
                yield break;
            }
            var full = string.Join("\n\n", reply.Content.Select(b => b.TryPickText(out var t) ? t.Text : null)
                .Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => t!.Trim()));
            yield return new OwlieChunk(null, new OwlieAnswer(full.Length > 0 ? full : "Sorry, I don't have an answer for that. Try asking it another way, or open Help."));
        }

        public async Task<OwlieCheck> CheckAsync(CancellationToken ct)
        {
            try
            {
                await Client.Models.Retrieve(settings.Model, cancellationToken: ct);
                return new OwlieCheck(true, $"Owlie can reach Claude ({settings.Model}).");
            }
            catch (Anthropic4xxException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                log.LogWarning(ex, "Owlie check: the AI service refused the server's credentials.");
                return new OwlieCheck(false, HasKey
                    ? "The AI service refused the key. Check Owlie:ApiKey in the server settings, or create a new key."
                    : "There is no key for the AI service yet. Put one in Owlie:ApiKey in the server settings.");
            }
            catch (Anthropic4xxException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
            {
                log.LogWarning(ex, "Owlie check: the model {Model} was not found.", settings.Model);
                return new OwlieCheck(false, $"The key works, but it can't use the model {settings.Model}. Check Owlie:Model in the server settings.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                log.LogWarning(ex, "Owlie check failed.");
                return new OwlieCheck(false, HasKey
                    ? "The server couldn't reach the AI service. Check its internet connection, then try again."
                    : "There is no key for the AI service yet. Put one in Owlie:ApiKey in the server settings.");
            }
        }

        /// <summary>What to tell the person when the AI service fails, with the status to send.</summary>
        private OwlieUnavailableException Unavailable(Exception ex)
        {
            switch (ex)
            {
                case AnthropicRateLimitException:
                    log.LogWarning(ex, "Owlie: the AI service is rate limiting this server.");
                    return new("Owlie is answering a lot of questions right now. Try again in a minute.", StatusCodes.Status503ServiceUnavailable);
                case Anthropic4xxException { StatusCode: HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden }:
                    log.LogError(ex, "Owlie: the AI service refused the server's credentials (key found: {HasKey}).", HasKey);
                    return new(HasKey
                        ? "Owlie isn't set up correctly on the server. Let the Super Admin know."
                        : "Owlie isn't set up on this server yet. Let the Super Admin know.", StatusCodes.Status503ServiceUnavailable);
                case AnthropicApiException:
                    log.LogError(ex, "Owlie: the AI service returned an error.");
                    return new("Owlie couldn't answer just now. Try again in a moment.", StatusCodes.Status502BadGateway);
                default:
                    // No credentials at all, or the service could not be reached.
                    log.LogError(ex, "Owlie: could not reach the AI service.");
                    return new(HasKey
                        ? "Owlie couldn't reach its AI service. Try again in a moment."
                        : "Owlie isn't set up on this server yet. Let the Super Admin know.", StatusCodes.Status503ServiceUnavailable);
            }
        }

        private static Effort EffortOf(string? value) => value?.Trim().ToLowerInvariant() switch
        {
            "medium" => Effort.Medium,
            "high" => Effort.High,
            _ => Effort.Low
        };
    }
}
