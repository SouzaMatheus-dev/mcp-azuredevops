using System.Net;
using System.Text;

namespace McpAzureDevOps.Tests;

internal sealed class StubHandler : HttpMessageHandler
{
    public HttpRequestMessage? LastRequest { get; private set; }

    public string Response { get; set; } = """{"count":0,"value":[]}""";

    public HttpStatusCode StatusCode { get; set; } = HttpStatusCode.OK;

    public int Calls { get; private set; }

    public List<(string Method, string Url)> Requests { get; } = [];

    public Func<HttpRequestMessage, HttpResponseMessage>? Callback { get; set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Calls++;
        LastRequest = request;
        Requests.Add((request.Method.Method, request.RequestUri?.ToString() ?? string.Empty));
        if (Callback is not null)
        {
            return Task.FromResult(Callback(request));
        }

        var response = new HttpResponseMessage(StatusCode)
        {
            Content = new StringContent(Response, Encoding.UTF8, "application/json"),
        };
        response.Headers.TryAddWithoutValidation("ETag", "\"stub-etag\"");
        return Task.FromResult(response);
    }
}
