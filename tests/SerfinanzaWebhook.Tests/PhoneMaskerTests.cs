using SerfinanzaWebhook.Api.Utils;

namespace SerfinanzaWebhook.Tests;

public class PhoneMaskerTests
{
    [Theory]
    [InlineData("573001234567", "57300****567")]
    [InlineData("  573001234567  ", "57300****567")]
    [InlineData("12345678", "12****78")]
    [InlineData("12345", "12****45")]
    [InlineData("1234", "****")]
    [InlineData("", "****")]
    [InlineData("   ", "****")]
    [InlineData(null, "****")]
    public void Mask_ShouldHideMiddleDigits(string? input, string expected)
    {
        Assert.Equal(expected, PhoneMasker.Mask(input));
    }

    [Fact]
    public void MaskPath_ShouldMaskPhoneInConversationsRoute()
    {
        var masked = PhoneMasker.MaskPath("/api/conversations/573001234567");
        Assert.Equal("/api/conversations/57300****567", masked);
    }

    [Fact]
    public void MaskPath_ShouldLeaveWebhookRouteUnchanged()
    {
        var masked = PhoneMasker.MaskPath("/api/webhook/whatsapp");
        Assert.Equal("/api/webhook/whatsapp", masked);
    }
}
