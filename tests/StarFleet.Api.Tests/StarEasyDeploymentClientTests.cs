using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using StarFleet.Api.Integrations.Star;
using Xunit;

namespace StarFleet.Api.Tests;

public sealed class StarEasyDeploymentClientTests
{
    [Fact]
    public async Task Upload_sends_star_configuration_format_as_a_json_object()
    {
        const string scf = """
            {
              "title": "star_configuration",
              "version": "1.4.0",
              "configurations": []
            }
            """;
        using var document = JsonDocument.Parse(scf);
        var handler = new CaptureRequestHandler();
        using var http = new HttpClient(handler);
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Star:EasyDeployment:ApiKey"] = "test-api-key",
            ["Star:EasyDeployment:BaseUrl"] = "https://easy-deployment.smcs.io/api/v1/"
        }).Build();
        var client = new StarEasyDeploymentClient(http, settings);

        var id = await client.UploadConfigurationAsync("store.json", document.RootElement.Clone(), CancellationToken.None);

        Assert.Equal("configuration-123", id);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("https://easy-deployment.smcs.io/api/v1/configurations/upload", handler.RequestUri?.ToString());
        Assert.Equal("test-api-key", handler.ApiKey);
        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal("store.json", body.RootElement.GetProperty("file_name").GetString());
        var sentScf = body.RootElement.GetProperty("star_configuration_format");
        Assert.Equal(JsonValueKind.Object, sentScf.ValueKind);
        Assert.Equal("star_configuration", sentScf.GetProperty("title").GetString());
    }

    private sealed class CaptureRequestHandler : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? ApiKey { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            ApiKey = request.Headers.GetValues("X-Api-Key").Single();
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"id\":\"configuration-123\"}", Encoding.UTF8, "application/json")
            };
        }
    }
}
