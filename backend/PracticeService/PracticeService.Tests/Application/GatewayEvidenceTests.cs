using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PracticeService.Domain;
using PracticeService.Persistence;
using System.Net;
using System.Text;
using Xunit;

namespace PracticeService.Tests.Application;

/// <summary>证据提交载荷：挖空题用 CLOZE，错题轮这类额外练习用 kind=extra。</summary>
public sealed class GatewayEvidenceTests
{
    [Fact]
    public async Task Evidence_payload_carries_the_cloze_answer_kind_and_the_extra_evidence_kind()
    {
        var handler = new CapturingHandler();
        var client = new GatewayClient(
            new StubHttpClientFactory(new HttpClient(handler) { BaseAddress = new Uri("http://gateway") }),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Gateway:ServiceKey"] = "test-key" }).Build(),
            NullLogger<GatewayClient>.Instance);
        var now = DateTimeOffset.UtcNow;
        var question = new PracticeQuestion(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), PracticeQuestionKind.Cloze,
            "二叉树是一种常用的数据结构：{{c1::二叉树}}。", [], ["二叉树"], null, 2, 2, null, [],
            QuestionStatus.Ready, 1, now, now);
        var session = new PracticeSession(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            PracticeSessionMode.Random, Guid.NewGuid(), "snapshot-1", null, [question.QuestionId],
            [new PracticeAnswer(Guid.NewGuid(), question.QuestionId, Guid.NewGuid(), ["二叉树"], true, null, 5, 1, 1000, 1, "test-v1", now)],
            null, 1,
            PracticeSessionStatus.Active, null, null, now, now, null)
        {
            EvidenceKind = "extra"
        };

        await client.SubmitEvidenceAsync(session, [question], Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.NotNull(handler.Body);
        Assert.Contains("\"answerKind\":\"CLOZE\"", handler.Body, StringComparison.Ordinal);
        Assert.Contains("\"kind\":\"extra\"", handler.Body, StringComparison.Ordinal);
    }

    private sealed class StubHttpClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"data\":{}}", Encoding.UTF8, "application/json")
            };
        }
    }
}
