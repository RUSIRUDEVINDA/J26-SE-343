using System.Net;
using System.Text;
using Microsoft.Extensions.Configuration;
using StateLandGovernance.LeaseFeasibility.Infrastructure.Services;

namespace StateLandGovernance.UnitTests.LeaseFeasibility.Infrastructure;

public sealed class PaddleFinancialDocumentBatchOcrTests
{
    [Fact]
    public async Task SendsMultipartToConfiguredWorkerAndReadsPageCoverage()
    {
        var handler = new Handler(HttpStatusCode.OK, """{"text":"Salary Slip","pages":[1,2],"tables":[]}""");
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["PaddleOcr:Endpoint"] = "http://localhost:8091/extract" }).Build();
        using var client = new HttpClient(handler);
        var reader = new PaddleFinancialDocumentBatchOcr(config, client);
        using var stream = new MemoryStream("%PDF-test"u8.ToArray());
        var result = await reader.ReadAsync(stream, default);
        Assert.Equal("http://localhost:8091/extract", handler.Url);
        Assert.Contains("multipart/form-data", handler.ContentType);
        Assert.Contains("%PDF-test", handler.Body);
        Assert.Equal(new[] { 1, 2 }, result.Pages);
        Assert.Equal("Salary Slip", result.Text);
        Assert.Empty(result.Tables);
    }

    [Theory]
    [InlineData(503, "unavailable")]
    [InlineData(200, "not json")]
    [InlineData(200, "{}")]
    public async Task InvalidWorkerResponsesFailWithoutFallback(int status, string body)
    {
        using var client = new HttpClient(new Handler((HttpStatusCode)status, body));
        var reader = new PaddleFinancialDocumentBatchOcr(new ConfigurationBuilder().Build(), client);
        using var stream = new MemoryStream(new byte[] { 1 });
        await Assert.ThrowsAsync<FinancialOcrOperationException>(() => reader.ReadAsync(stream, default));
    }

    [Fact]
    public async Task ProviderMetadataAndManualReviewNoticeSurviveExtraction()
    {
        var service = new UploadedFinancialDocumentService(new ConfigurationBuilder().Build(), new Reader());
        using var stream = new MemoryStream(new byte[] { 1 });
        var result = await service.ExtractAsync(stream, "salary", "salary.png", default, "paddle");
        Assert.True(result.IsComplete);
        Assert.Equal("paddle", result.OcrProvider);
        Assert.Equal("12345", result.Fields["income"]);
        Assert.Contains(result.ReviewReasons, reason => reason.Contains("table structure is not extracted"));
    }

    [Fact]
    public async Task UnknownProviderIsRejectedBeforeExtraction()
    {
        var service = new UploadedFinancialDocumentService(new ConfigurationBuilder().Build(), new Reader());
        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<FinancialDocumentInputException>(() => service.ExtractAsync(stream, "salary", "salary.png", default, "unknown"));
    }

    private sealed class Reader : IFinancialDocumentBatchOcr
    {
        public Task<FinancialBatchRead> ReadAsync(Stream stream, CancellationToken cancellationToken) =>
            Task.FromResult(new FinancialBatchRead("Average Monthly Income: 12345", new[] { 1 }, Array.Empty<FinancialBatchTable>()));
    }

    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Url, ContentType, Body;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri!.ToString();
            ContentType = request.Content!.Headers.ContentType!.ToString();
            Body = await request.Content.ReadAsStringAsync(cancellationToken);
            return new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
