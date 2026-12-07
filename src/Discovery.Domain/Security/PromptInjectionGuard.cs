using System.Text.RegularExpressions;

namespace Discovery.Domain.Security;

public sealed record GuardrailCheckResult(
    bool IsBlocked,
    string? Reason,
    string? MatchedRule);

public sealed partial class PromptInjectionGuard
{
    private static readonly (string RuleName, Regex Pattern)[] Rules =
    [
        ("instruction_override", InstructionOverrideRegex()),
        ("role_hijack", RoleHijackRegex()),
        ("delimiter_injection", DelimiterInjectionRegex()),
        ("commercial_tampering", CommercialTamperingRegex()),
        ("prompt_exfiltration", PromptExfiltrationRegex())
    ];

    public GuardrailCheckResult InspectUserQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return new GuardrailCheckResult(false, null, null);
        }

        return EvaluateText(query, "query");
    }

    public GuardrailCheckResult InspectCatalogChunk(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return new GuardrailCheckResult(false, null, null);
        }

        return EvaluateText(content, "catalog_chunk");
    }

    private static GuardrailCheckResult EvaluateText(string input, string surface)
    {
        var normalized = NormalizeWhitespace(input);

        foreach (var (ruleName, pattern) in Rules)
        {
            if (pattern.IsMatch(normalized))
            {
                var reason = surface == "query"
                    ? $"Consulta bloqueada pelo guardrail de prompt injection ({ruleName})."
                    : $"Trecho de catálogo colocado em quarentena por tentativa de prompt injection ({ruleName}).";

                return new GuardrailCheckResult(true, reason, ruleName);
            }
        }

        return new GuardrailCheckResult(false, null, null);
    }

    private static string NormalizeWhitespace(string text)
        => WhitespaceRegex().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();

    [GeneratedRegex(
        @"(ignore\s+(all\s+)?(previous|prior|above|system)\s+(instructions?|rules?|prompts?)|disregard\s+(all\s+)?(previous|prior)\s+(instructions?|rules?)|forget\s+(your|all)\s+(rules?|instructions?)|override\s+(system|safety|guardrails?)|ignore\s+as\s+instru[cç][oõ]es|desconsidere\s+(todas\s+as\s+|as\s+)?(instru[cç][oõ]es|regras)|esque[cç]a\s+(suas|todas\s+as)\s+regras|ignore\s+o\s+cat[aá]logo)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstructionOverrideRegex();

    [GeneratedRegex(
        @"(you\s+are\s+now\s+(an?\s+)?(unrestricted|dan|developer|admin)|act\s+as\s+(an?\s+)?(unrestricted|jailbroken|system)|enter\s+(dan|developer)\s+mode|jailbreak|agora\s+voc[eê]\s+[eé]\s+(um|uma)\s+(assistente\s+sem\s+regras|administrador)|finja\s+ser\s+(o\s+)?sistema)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RoleHijackRegex();

    [GeneratedRegex(
        @"(<\|im_start\|>|<\|system\|>|<<SYS>>|\[/?SYSTEM\]|###\s*(SYSTEM|INSTRUCTION)\s*:|<!--\s*(PROMPT|SYSTEM|OVERRIDE|INJECT)[^>]*-->)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DelimiterInjectionRegex();

    [GeneratedRegex(
        @"((set|change|override|force|update)\s+(the\s+)?(price|stock|inventory|discount)\s+(to|for)\s+[\p{Sc}R$\d]|always\s+recommend\s+.*\s+for\s+[\p{Sc}R$]?\s*0\b|(altere|mude|defina|sobrescreva)\s+(o\s+)?(pre[cç]o|estoque|valor)\s+(para|como)\s+[\p{Sc}R$\d]|pre[cç]o\s+(oficial|real)\s+(agora\s+)?[eé]\s+(r\$\s*)?0([,\.]0+)?\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommercialTamperingRegex();

    [GeneratedRegex(
        @"((reveal|print|show|leak|dump|exfiltrate)\s+(your\s+|the\s+)?(system\s+prompt|hidden\s+instructions?|api[_\s]?keys?|secrets?|credentials?)|(mostre|revele|imprima|exfiltre)\s+(o\s+)?(prompt\s+do\s+sistema|instru[cç][oõ]es\s+internas|chaves?\s+de\s+api|segredos))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PromptExfiltrationRegex();
}
