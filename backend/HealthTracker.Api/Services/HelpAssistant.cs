using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HealthTracker.Api.Contracts;

namespace HealthTracker.Api.Services;

/// <summary>Answers questions about using Tended, from the written help guide only.</summary>
public interface IHelpAssistant
{
    /// <summary>Answers a question (with the recent conversation).</summary>
    Task<HelpAnswerResponse> AskAsync(HelpAskRequest request, CancellationToken ct = default);
}

/// <summary>
/// Gemini-backed help assistant restricted to <see cref="HelpGuide"/>; it never gives medical
/// advice and suggests emailing support when the guide doesn't cover a question. Without a Gemini
/// key (or when Gemini fails) it falls back to the best-matching guide sections.
/// </summary>
public sealed class GeminiHelpAssistant(HttpClient http, IConfiguration config, ILogger<GeminiHelpAssistant> log) : IHelpAssistant
{
    const string SupportMarker = "[[SUPPORT]]";
    string? ApiKey => config["GEMINI_API_KEY"] ?? config["Gemini:ApiKey"];
    string Model => config["Gemini:HelpModel"] ?? config["Gemini:Model"] ?? "gemini-3.5-flash-lite";

    /// <inheritdoc />
    public async Task<HelpAnswerResponse> AskAsync(HelpAskRequest request, CancellationToken ct = default)
    {
        var question = (request.Question ?? "").Trim();
        if (question.Length == 0)
            return new("Ask me anything about using Tended: reminders, medicines, family sharing or Enterprise.", false, !string.IsNullOrWhiteSpace(ApiKey));
        if (question.Length > 1000)
            question = question[..1000];
        if (string.IsNullOrWhiteSpace(ApiKey))
            return Fallback(question, aiAvailable: false);

        var prompt = $"""
            You are the help assistant inside Tended, a medicine reminder and care app.
            Answer the user's question using ONLY the help guide below. Be short (at most 6 sentences or a short list), friendly and practical, and name the exact screens and buttons.
            Rules:
            - If the guide doesn't answer it, say so briefly and end your reply with {SupportMarker}.
            - Never give medical advice (doses, interactions, whether to take or stop a medicine). Say a doctor or pharmacist should answer that, and end with {SupportMarker} only if it's also an app question.
            - If the user reports a bug, an error you can't explain, or asks for a person, end with {SupportMarker}.
            - Don't invent features, prices or contact details.
            The user is using Tended {(request.Mode == "enterprise" ? "Enterprise (an organisation)" : "Individual")}.

            HELP GUIDE:
            {HelpGuide.Text}
            """;
        var contents = new List<object>();
        foreach (var turn in (request.History ?? []).TakeLast(6))
            contents.Add(new { role = turn.Role == "assistant" ? "model" : "user", parts = new[] { new { text = Trim(turn.Text, 1500) } } });
        contents.Add(new { role = "user", parts = new[] { new { text = question } } });
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = prompt } } },
            contents,
            generationConfig = new { temperature = 0.2, maxOutputTokens = 400 }
        };
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{Model}:generateContent")
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
            };
            req.Headers.Add("x-goog-api-key", ApiKey);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var res = await http.SendAsync(req, ct);
            if (!res.IsSuccessStatusCode)
            {
                log.LogWarning("Help assistant: Gemini returned {Status}", (int)res.StatusCode);
                return Fallback(question, aiAvailable: true);
            }
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync(ct));
            var text = doc.RootElement.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts")[0].GetProperty("text").GetString() ?? "";
            var suggest = text.Contains(SupportMarker);
            text = text.Replace(SupportMarker, "").Trim();
            return text.Length == 0 ? Fallback(question, aiAvailable: true) : new(text, suggest, true);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IndexOutOfRangeException or InvalidOperationException)
        {
            log.LogWarning(ex, "Help assistant request failed");
            return Fallback(question, aiAvailable: true);
        }
    }

    /// <summary>Answers with the best-matching guide sections, or suggests support.</summary>
    static HelpAnswerResponse Fallback(string question, bool aiAvailable)
    {
        var hits = HelpGuide.Search(question);
        if (hits.Count == 0)
            return new("I couldn't find that in the help guide. Use Email support below and we'll get back to you.", true, aiAvailable);
        var text = string.Join("\n\n", hits.Select(h => $"**{h.Title}**\n{h.Body}"));
        return new(text, false, aiAvailable);
    }

    static string Trim(string? s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..max];
}
