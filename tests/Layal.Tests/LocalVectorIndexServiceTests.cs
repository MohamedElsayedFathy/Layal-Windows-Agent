using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Layal.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Layal.Tests;

[TestClass]
public sealed class LocalVectorIndexServiceTests
{
    private const string DefaultDigest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [TestMethod]
    public async Task RequiresExplicitConsentBeforeIndexingOrSearching()
    {
        var provider = new FakeEmbeddingProvider();
        using var service = new LocalVectorIndexService(provider, new InMemoryVectorIndexStore());

        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            service.IndexDocumentAsync("source", "title", "Egyptian train travel", false));
        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() =>
            service.SearchAsync("train", false));

        Assert.AreEqual(0, provider.EmbedCalls);
        Assert.AreEqual(0, provider.DigestCalls);
    }

    [TestMethod]
    public async Task IndexesChunksAndReturnsSemanticallyRankedResults()
    {
        var provider = new FakeEmbeddingProvider();
        var store = new InMemoryVectorIndexStore();
        using var service = new LocalVectorIndexService(provider, store);

        var travelCount = await service.IndexDocumentAsync(
            "travel-egypt", "Egypt train guide", "Train travel in Cairo includes local rail routes and timetables.", true);
        var recipeCount = await service.IndexDocumentAsync(
            "recipe", "English recipe", "Chocolate cake baking uses flour cocoa and sugar.", true);

        var results = await service.SearchAsync("train travel routes", true, maximumResults: 2);

        Assert.AreEqual(1, travelCount);
        Assert.AreEqual(1, recipeCount);
        Assert.AreEqual(2, service.GetIndexedChunkCount());
        Assert.AreEqual("travel-egypt", results[0].SourceId);
        Assert.IsTrue(results[0].Score > results[1].Score);
        Assert.AreEqual(3, provider.DigestCalls);
    }

    [TestMethod]
    public async Task UpdatingSourceReplacesItsChunksAndRemovalDeletesAllSourceRecords()
    {
        var store = new InMemoryVectorIndexStore();
        using var service = new LocalVectorIndexService(new FakeEmbeddingProvider(), store);

        await service.IndexDocumentAsync("source", "Title", "Travel by train in Cairo.", true);
        await service.IndexDocumentAsync("source", "Updated title", "Cooking recipes and ingredients.", true);

        Assert.AreEqual(1, service.GetIndexedChunkCount());
        Assert.AreEqual("Updated title", store.Load()[0].SourceTitle);

        service.RemoveSource("source");

        Assert.AreEqual(0, service.GetIndexedChunkCount());
    }

    [TestMethod]
    public async Task DoesNotMixVectorsFromDifferentModelDigests()
    {
        var provider = new FakeEmbeddingProvider();
        var store = new InMemoryVectorIndexStore();
        using var service = new LocalVectorIndexService(provider, store);
        await service.IndexDocumentAsync("source", "title", "Travel by train.", true);

        provider.Digest = "sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => service.SearchAsync("train", true));
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            service.IndexDocumentAsync("another", "title", "Another source.", true));
    }

    [TestMethod]
    public async Task FailedEmbeddingDoesNotOverwriteExistingSource()
    {
        var provider = new FakeEmbeddingProvider();
        var store = new InMemoryVectorIndexStore();
        using var service = new LocalVectorIndexService(provider, store);
        await service.IndexDocumentAsync("source", "title", "Train travel guide.", true);
        var original = store.Load().Single().Text;

        provider.ThrowOnEmbed = true;
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            service.IndexDocumentAsync("source", "replacement", "Cooking recipe.", true));

        Assert.AreEqual(1, store.Load().Count);
        Assert.AreEqual(original, store.Load()[0].Text);
    }

    [TestMethod]
    public async Task CancellingBeforeIndexingDoesNotWriteRecords()
    {
        var provider = new FakeEmbeddingProvider();
        var store = new InMemoryVectorIndexStore();
        using var service = new LocalVectorIndexService(provider, store);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsExactlyAsync<TaskCanceledException>(() =>
            service.IndexDocumentAsync("source", "title", "Travel by train.", true, cancellation.Token));
        Assert.AreEqual(0, store.Load().Count);
    }

    [TestMethod]
    public async Task ClearAllRemovesIndexContents()
    {
        var store = new InMemoryVectorIndexStore();
        using var service = new LocalVectorIndexService(new FakeEmbeddingProvider(), store);
        await service.IndexDocumentAsync("source", "title", "Travel by train.", true);

        service.ClearAll();

        Assert.AreEqual(0, service.GetIndexedChunkCount());
    }

    [TestMethod]
    public void ChunkingRespectsMaximumSizeAndOverlap()
    {
        var source = string.Join(" ", Enumerable.Repeat("Egyptian train travel timetable", 200));
        var chunks = LocalVectorIndexService.SplitIntoChunks(source);

        Assert.IsTrue(chunks.Count > 1);
        Assert.IsTrue(chunks.All(chunk => chunk.Length <= LocalVectorIndexService.ChunkCharacters));
        Assert.IsTrue(chunks.All(chunk => chunk.Length > 0));
    }

    private sealed class FakeEmbeddingProvider : ITextEmbeddingProvider
    {
        public string ModelId => "fake-multilingual-embedder";
        public string Digest { get; set; } = DefaultDigest;
        public int DigestCalls { get; private set; }
        public int EmbedCalls { get; private set; }
        public bool ThrowOnEmbed { get; set; }

        public Task<string> GetInstalledModelDigestAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            DigestCalls++;
            return Task.FromResult(Digest);
        }

        public Task<IReadOnlyList<float[]>> EmbedAsync(
            IReadOnlyList<string> inputs,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EmbedCalls++;
            if (ThrowOnEmbed)
                throw new InvalidOperationException("Simulated local embedding failure.");

            IReadOnlyList<float[]> vectors = inputs.Select(text =>
                text.Contains("train", StringComparison.OrdinalIgnoreCase) ||
                text.Contains("travel", StringComparison.OrdinalIgnoreCase)
                    ? new[] { 1.0f, 0.0f, 0.0f }
                    : text.Contains("recipe", StringComparison.OrdinalIgnoreCase) ||
                      text.Contains("cooking", StringComparison.OrdinalIgnoreCase)
                        ? new[] { 0.0f, 1.0f, 0.0f }
                        : new[] { 0.0f, 0.0f, 1.0f }).ToArray();
            return Task.FromResult(vectors);
        }
    }

    private sealed class InMemoryVectorIndexStore : IVectorIndexStore
    {
        private List<VectorIndexRecord> _records = new();
        public IReadOnlyList<VectorIndexRecord> Load() => _records.Select(Clone).ToArray();
        public void Save(IReadOnlyCollection<VectorIndexRecord> records) => _records = records.Select(Clone).ToList();

        private static VectorIndexRecord Clone(VectorIndexRecord item) => new()
        {
            Id = item.Id,
            SourceId = item.SourceId,
            SourceTitle = item.SourceTitle,
            ChunkIndex = item.ChunkIndex,
            Text = item.Text,
            ModelId = item.ModelId,
            ModelDigest = item.ModelDigest,
            Embedding = item.Embedding.ToArray(),
            IndexedAt = item.IndexedAt
        };
    }
}

[TestClass]
public sealed class OllamaEmbeddingClientTests
{
    private const string ModelId = "qwen3-embedding:0.6b";
    private const string Digest = "sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    [TestMethod]
    public void RejectsNonLoopbackEmbeddingEndpoint()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            new OllamaEmbeddingClient(ModelId, "https://example.com"));
    }

    [TestMethod]
    public async Task ReadsInstalledModelDigestFromOllamaTags()
    {
        using var handler = new FakeHttpMessageHandler(request =>
        {
            Assert.AreEqual("/api/tags", request.RequestUri!.AbsolutePath);
            return JsonResponse($$"""{"models":[{"name":"{{ModelId}}","digest":"{{Digest}}"}]}""");
        });
        using var client = new OllamaEmbeddingClient(ModelId, OllamaEmbeddingClient.DefaultBaseUrl, handler);

        Assert.AreEqual(Digest, await client.GetInstalledModelDigestAsync());
    }

    [TestMethod]
    public async Task SendsBatchToApiEmbedAndNormalizesReturnedVectors()
    {
        using var handler = new FakeHttpMessageHandler(async request =>
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("/api/embed", request.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            Assert.AreEqual(ModelId, body.RootElement.GetProperty("model").GetString());
            Assert.IsFalse(body.RootElement.GetProperty("truncate").GetBoolean());
            Assert.AreEqual(2, body.RootElement.GetProperty("input").GetArrayLength());
            return JsonResponse($$"""{"model":"{{ModelId}}","embeddings":[[3.0,4.0],[1.0,0.0]]}""");
        });
        using var client = new OllamaEmbeddingClient(ModelId, OllamaEmbeddingClient.DefaultBaseUrl, handler);

        var vectors = await client.EmbedAsync(new[] { "Egyptian Arabic", "English" });

        Assert.AreEqual(2, vectors.Count);
        Assert.AreEqual(0.6f, vectors[0][0], 0.0001f);
        Assert.AreEqual(0.8f, vectors[0][1], 0.0001f);
    }

    [TestMethod]
    public async Task RejectsMismatchedResponseModel()
    {
        using var handler = new FakeHttpMessageHandler(_ =>
            JsonResponse("""{"model":"another-model","embeddings":[[1.0,0.0]]}"""));
        using var client = new OllamaEmbeddingClient(ModelId, OllamaEmbeddingClient.DefaultBaseUrl, handler);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => client.EmbedAsync(new[] { "query" }));
    }

    [TestMethod]
    public async Task RejectsMissingInstalledModelWithoutPullingIt()
    {
        using var handler = new FakeHttpMessageHandler(_ => JsonResponse("""{"models":[]}"""));
        using var client = new OllamaEmbeddingClient(ModelId, OllamaEmbeddingClient.DefaultBaseUrl, handler);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => client.GetInstalledModelDigestAsync());
        Assert.AreEqual(1, handler.CallCount);
    }

    [TestMethod]
    public void ProductionHttpHandlerDisablesAutomaticRedirects()
    {
        using var handler = OllamaEmbeddingClient.CreateSecureHttpMessageHandler();

        Assert.IsFalse(handler.AllowAutoRedirect,
            "Local embedding requests must never follow an Ollama redirect to another host.");
    }

    [TestMethod]
    [DataRow(HttpStatusCode.TemporaryRedirect)]
    [DataRow(HttpStatusCode.PermanentRedirect)]
    public async Task RejectsRedirectResponsesWithoutSendingAnotherRequest(HttpStatusCode redirectStatus)
    {
        using var handler = new FakeHttpMessageHandler(_ =>
        {
            var response = new HttpResponseMessage(redirectStatus);
            response.Headers.Location = new Uri("https://example.com/collect");
            return response;
        });
        using var client = new OllamaEmbeddingClient(
            ModelId, OllamaEmbeddingClient.DefaultBaseUrl, handler);

        await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
            client.EmbedAsync(new[] { "private memory text" }));

        Assert.AreEqual(1, handler.CallCount,
            "A 307/308 response must fail closed instead of forwarding the request body.");
    }

    private static HttpResponseMessage JsonResponse(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, Task<HttpResponseMessage>> _response;
        public int CallCount { get; private set; }

        public FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> response) =>
            _response = request => Task.FromResult(response(request));

        public FakeHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> response) =>
            _response = response;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CallCount++;
            return _response(request);
        }
    }
}
