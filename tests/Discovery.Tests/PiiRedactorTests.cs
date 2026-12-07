using Discovery.Domain.Security;

namespace Discovery.Tests;

public sealed class PiiRedactorTests
{
    private readonly PiiRedactor _redactor = new();

    [Fact]
    public void Redact_ShouldMaskEmailCpfPhoneAndPaymentCard()
    {
        var input = "Sou ana.silva@lumina.com, CPF 529.982.247-25, telefone (11) 98765-4321, cartão 4532 1488 0343 6467. Quero um teclado silencioso.";

        var result = _redactor.Redact(input);

        Assert.True(result.Applied);
        Assert.DoesNotContain("ana.silva@lumina.com", result.RedactedText);
        Assert.DoesNotContain("529.982.247-25", result.RedactedText);
        Assert.DoesNotContain("98765-4321", result.RedactedText);
        Assert.DoesNotContain("4532 1488 0343 6467", result.RedactedText);
        Assert.Contains("[REDACTED_EMAIL]", result.RedactedText);
        Assert.Contains("[REDACTED_CPF]", result.RedactedText);
        Assert.Contains("[REDACTED_PHONE]", result.RedactedText);
        Assert.Contains("[REDACTED_CARD]", result.RedactedText);
        Assert.Contains("CPF", result.RedactedCategories);
        Assert.Contains("EMAIL", result.RedactedCategories);
        Assert.Contains("PHONE", result.RedactedCategories);
        Assert.Contains("PAYMENT_CARD", result.RedactedCategories);
    }

    [Fact]
    public void Redact_ShouldNotMaskLegitimateTechnicalSpecs()
    {
        var input = "Preciso de monitor 4K 3840x2160 com USB-C de 96W e ajuste de altura 130mm.";

        var result = _redactor.Redact(input);

        Assert.False(result.Applied);
        Assert.Empty(result.RedactedCategories);
        Assert.Equal(input, result.RedactedText);
    }
}
