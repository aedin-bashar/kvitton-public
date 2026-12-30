using Kvitton.Application.ReceiptAnalysis;
using Kvitton.Domain.Receipts;

namespace Kvitton.Application.Tests.ReceiptAnalysis;

public class ReceiptAnalysisRequestTests
{
    [Fact]
    public void A_request_carries_the_receipt_its_bytes_and_what_they_are()
    {
        var receiptId = ReceiptId.New();
        using var content = new MemoryStream([1, 2, 3]);

        var request = new ReceiptAnalysisRequest(receiptId, content, "image/jpeg");

        Assert.Equal(receiptId, request.ReceiptId);
        Assert.Same(content, request.Content);
        Assert.Equal("image/jpeg", request.ContentType);
    }

    [Fact]
    public void A_request_names_the_receipt_it_is_for()
    {
        using var content = new MemoryStream();

        Assert.Throws<ArgumentException>(
            () => new ReceiptAnalysisRequest(default, content, "image/jpeg"));
    }

    [Fact]
    public void A_request_without_bytes_is_not_a_request() =>
        Assert.Throws<ArgumentNullException>(
            () => new ReceiptAnalysisRequest(ReceiptId.New(), null!, "image/jpeg"));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_request_says_what_the_bytes_are(string contentType)
    {
        using var content = new MemoryStream();

        Assert.Throws<ArgumentException>(
            () => new ReceiptAnalysisRequest(ReceiptId.New(), content, contentType));
    }

    [Fact]
    public void A_request_without_a_content_type_is_refused_the_same_way()
    {
        using var content = new MemoryStream();

        Assert.Throws<ArgumentNullException>(
            () => new ReceiptAnalysisRequest(ReceiptId.New(), content, null!));
    }
}
