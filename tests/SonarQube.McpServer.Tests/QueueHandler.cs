using System.Net;
using System.Text;

namespace SonarQube.McpServer.Tests;

internal sealed record CapturedRequest(string Uri, string? Authorization);

internal sealed class QueueHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();

    public List<CapturedRequest> Requests { get; } = [];

    public void Enqueue(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        _responses.Enqueue(() => new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        });
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(new CapturedRequest(request.RequestUri?.PathAndQuery ?? "", request.Headers.Authorization?.ToString()));
        if (_responses.Count == 0)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent("{\"errors\":[{\"msg\":\"sem mock\"}]}", Encoding.UTF8, "application/json"),
            });
        }

        return Task.FromResult(_responses.Dequeue()());
    }
}
