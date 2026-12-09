using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Layal.Services;

public interface ITextEmbeddingProvider
{
    string ModelId { get; }
    Task<string> GetInstalledModelDigestAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, CancellationToken cancellationToken = default);
}

public sealed class OllamaEmbeddingClient : ITextEmbeddingProvider, IDisposable
{
    public const string DefaultBaseUrl = "http://127.0.0.1:11434";
    public const string RecommendedModelId = "qwen3-embedding:0.6b";
    public const int MaximumBatchSize = 16;
    public const int MaximumInputCharacters = 4_000;
    public const int MaximumEmbeddingDimensions = 4_096;
    private const int MaximumResponseBytes = 4 * 1024 * 1024;

    private readonly HttpClient _httpClient;
    private readonly Uri _baseUri;
    private bool _disposed;

    public OllamaEmbeddingClient(
        string modelId = RecommendedModelId,
        string baseUrl = DefaultBaseUrl)
    {
        ModelId = ValidateModelId(modelId);
        _baseUri = ValidateBaseUri(baseUrl);
        _httpClient = new HttpClient(CreateSecureHttpMessageHandler(), disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(90)
        };
    }

    // The injectable transport is internal and reserved for deterministic tests.
    // Production always uses the redirect-disabled handler created above.
    internal OllamaEmbeddingClient(
        string modelId,
        string baseUrl,
        HttpMessageHandler httpMessageHandler)
    {
        ArgumentNullException.ThrowIfNull(httpMessageHandler);
        ModelId = ValidateModelId(modelId);
        _baseUri = ValidateBaseUri(baseUrl);
        _httpClient = new HttpClient(httpMessageHandler, disposeHandler: false)
        {
            Timeout = TimeSpan.FromSeconds(90)
        };
    }

    internal static HttpClientHandler CreateSecureHttpMessageHandler() => new()
    {
        AllowAutoRedirect = false
    };

    public string ModelId { get; }

    public static Uri ValidateBaseUri(string? baseUrl)
    {
        var value = (baseUrl ?? string.Empty).Trim().TrimEnd('/');
        if (value.Length == 0 ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !uri.IsLoopback ||
            !string.IsNullOrEmpty(uri.UserInfo) ||
            !string.IsNullOrEmpty(uri.Query) ||
            !string.IsNullOrEmpty(uri.Fragment) ||
            (uri.AbsolutePath.Length > 0 && uri.AbsolutePath != "/"))
            throw new InvalidOperationException("The embedding endpoint must be an HTTP(S) loopback origin. Remote hosts are blocked.");

        return new Uri(uri.GetLeftPart(UriPartial.Authority) + "/", UriKind.Absolute);
    }

    public static string ValidateModelId(string? modelId)
    {
        var value = (modelId ?? string.Empty).Trim();
        if (value.Length is < 1 or > 200 || value.Any(char.IsControl))
            throw new ArgumentException("The local embedding model ID must contain 1 to 200 printable characters.", nameof(modelId));
        return value;
    }

    public async Task<string> GetInstalledModelDigestAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        using var response = await _httpClient.GetAsync(
            new Uri(_baseUri, "api/tags"),
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);
        var payload = await ReadBoundedResponseAsync(response, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(payload);

        if (!document.RootElement.TryGetProperty("models", out var models) ||
            models.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Ollama /api/tags did not return a models array.");

        foreach (var model in models.EnumerateArray())
        {
            if (!model.TryGetProperty("name", out var nameElement) ||
                nameElement.ValueKind != JsonValueKind.String ||
                !string.Equals(nameElement.GetString(), ModelId, StringComparison.OrdinalIgnoreCase))
                continue;

            if (!model.TryGetProperty("digest", out var digestElement) ||
                digestElement.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("Ollama reported the installed embedding model without a digest.");

            var digest = digestElement.GetString() ?? string.Empty;
            if (!IsSha256Digest(digest))
                throw new InvalidDataException("Ollama returned an invalid model digest.");
            return digest.ToLowerInvariant();
        }

        throw new InvalidOperationException(
            $"The local embedding model '{ModelId}' is not installed. Install it explicitly after reviewing its source, digest and license; Layal will not download models automatically.");
    }

    public async Task<IReadOnlyList<float[]>> EmbedAsync(
        IReadOnlyList<string> inputs,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(inputs);
        if (inputs.Count is < 1 or > MaximumBatchSize)
            throw new ArgumentOutOfRangeException(nameof(inputs), $"Embedding batches must contain 1 to {MaximumBatchSize} inputs.");

        var normalizedInputs = new string[inputs.Count];
        for (var index = 0; index < inputs.Count; index++)
        {
            var input = inputs[index]?.Trim() ?? string.Empty;
            if (input.Length is < 1 or > MaximumInputCharacters || input.Any(char.IsControl))
                throw new ArgumentException($"Embedding input {index} must contain 1 to {MaximumInputCharacters} printable characters.", nameof(inputs));
            normalizedInputs[index] = input;
        }

        var requestBody = JsonSerializer.Serialize(new
        {
            model = ModelId,
            input = normalizedInputs,
            truncate = false,
            keep_alive = "5m"
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_baseUri, "api/embed"))
        {
            Content = new StringContent(requestBody, Encoding.UTF8, "application/json")
        };
        using var response = await _httpClient.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var payload = await ReadBoundedResponseAsync(response, cancellationToken).ConfigureAwait(false);
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        if (!root.TryGetProperty("model", out var modelElement) ||
            modelElement.ValueKind != JsonValueKind.String ||
            !string.Equals(modelElement.GetString(), ModelId, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Ollama returned embeddings for a different model than requested.");

        if (!root.TryGetProperty("embeddings", out var embeddingArray) ||
            embeddingArray.ValueKind != JsonValueKind.Array ||
            embeddingArray.GetArrayLength() != normalizedInputs.Length)
            throw new InvalidDataException("Ollama returned a missing or mismatched embeddings array.");

        var result = new List<float[]>(embeddingArray.GetArrayLength());
        var expectedDimensions = -1;
        foreach (var item in embeddingArray.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Array ||
                item.GetArrayLength() is < 1 or > MaximumEmbeddingDimensions)
                throw new InvalidDataException("Ollama returned an embedding with an invalid dimension count.");
            if (expectedDimensions < 0)
                expectedDimensions = item.GetArrayLength();
            else if (item.GetArrayLength() != expectedDimensions)
                throw new InvalidDataException("Ollama returned inconsistent embedding dimensions.");

            var vector = new float[item.GetArrayLength()];
            double normSquared = 0.0;
            var position = 0;
            foreach (var scalar in item.EnumerateArray())
            {
                if (scalar.ValueKind != JsonValueKind.Number ||
                    !scalar.TryGetDouble(out var value) ||
                    !double.IsFinite(value) ||
                    value < -1_000_000.0 || value > 1_000_000.0)
                    throw new InvalidDataException("Ollama returned a non-finite or out-of-range embedding value.");
                vector[position++] = (float)value;
                normSquared += value * value;
            }

            if (normSquared <= 1e-20)
                throw new InvalidDataException("Ollama returned a zero-length embedding vector.");
            var norm = Math.Sqrt(normSquared);
            for (var index = 0; index < vector.Length; index++)
                vector[index] = (float)(vector[index] / norm);
            result.Add(vector);
        }

        return result;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _httpClient.Dispose();
    }

    internal static bool IsSha256Digest(string value) =>
        value.Length == 71 &&
        value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) &&
        value.AsSpan(7).ToString().All(Uri.IsHexDigit);

    private static async Task<byte[]> ReadBoundedResponseAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaximumResponseBytes)
            throw new InvalidDataException("The local Ollama response exceeded the configured size limit.");

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var block = new byte[8_192];
        while (true)
        {
            var read = await stream.ReadAsync(block.AsMemory(), cancellationToken).ConfigureAwait(false);
            if (read == 0)
                break;
            if (buffer.Length + read > MaximumResponseBytes)
                throw new InvalidDataException("The local Ollama response exceeded the configured size limit.");
            buffer.Write(block, 0, read);
        }
        return buffer.ToArray();
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(OllamaEmbeddingClient));
    }
}

public sealed class VectorIndexRecord
{
    public string Id { get; set; } = string.Empty;
    public string SourceId { get; set; } = string.Empty;
    public string SourceTitle { get; set; } = string.Empty;
    public int ChunkIndex { get; set; }
    public string Text { get; set; } = string.Empty;
    public string ModelId { get; set; } = string.Empty;
    public string ModelDigest { get; set; } = string.Empty;
    public float[] Embedding { get; set; } = Array.Empty<float>();
    public DateTimeOffset IndexedAt { get; set; }
}

public sealed record VectorSearchResult(
    string SourceId,
    string SourceTitle,
    int ChunkIndex,
    double Score,
    string Text);

public interface IVectorIndexStore
{
    IReadOnlyList<VectorIndexRecord> Load();
    void Save(IReadOnlyCollection<VectorIndexRecord> records);
}

public sealed class ProtectedSqliteVectorIndexStore : IVectorIndexStore
{
    private readonly ProtectedSqliteCollectionStore<VectorIndexRecord> _store;

    public ProtectedSqliteVectorIndexStore(string protectedStorePath)
    {
        _store = new ProtectedSqliteCollectionStore<VectorIndexRecord>(
            protectedStorePath, "vector-index", record => record.Id);
    }

    public IReadOnlyList<VectorIndexRecord> Load() =>
        _store.Load(new List<VectorIndexRecord>());

    public void Save(IReadOnlyCollection<VectorIndexRecord> records) =>
        _store.Save(records);
}

public sealed class LocalVectorIndexService : IDisposable
{
    public const int MaximumSourceCharacters = 250_000;
    public const int MaximumChunksPerSource = 128;
    public const int MaximumStoredChunks = 10_000;
    public const int ChunkCharacters = 1_200;
    public const int ChunkOverlapCharacters = 160;
    public const int EmbeddingBatchSize = OllamaEmbeddingClient.MaximumBatchSize;
    public const int MaximumResults = 8;
    public const int MaximumQueryCharacters = 2_000;

    private readonly ITextEmbeddingProvider _embeddingProvider;
    private readonly IVectorIndexStore _store;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _disposed;

    public LocalVectorIndexService(ITextEmbeddingProvider embeddingProvider, IVectorIndexStore store)
    {
        _embeddingProvider = embeddingProvider ?? throw new ArgumentNullException(nameof(embeddingProvider));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _ = OllamaEmbeddingClient.ValidateModelId(embeddingProvider.ModelId);
    }

    public async Task<int> IndexDocumentAsync(
        string sourceId,
        string sourceTitle,
        string text,
        bool explicitIndexConsent,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!explicitIndexConsent)
            throw new UnauthorizedAccessException("Explicit consent is required before text is sent to the local embedding model or saved in the vector index.");

        sourceId = ValidateSourceId(sourceId);
        sourceTitle = ValidateSourceTitle(sourceTitle);
        text = ValidateDocumentText(text);
        var chunks = SplitIntoChunks(text);
        if (chunks.Count is < 1 or > MaximumChunksPerSource)
            throw new InvalidOperationException($"A source may produce at most {MaximumChunksPerSource} indexed chunks.");

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var digest = await _embeddingProvider.GetInstalledModelDigestAsync(cancellationToken).ConfigureAwait(false);
            ValidateDigest(digest);
            var existing = _store.Load().ToList();
            EnsureIndexIdentity(existing, _embeddingProvider.ModelId, digest);
            var retained = existing
                .Where(record => !string.Equals(record.SourceId, sourceId, StringComparison.Ordinal))
                .ToList();

            var indexedAt = DateTimeOffset.UtcNow;
            var newRecords = new List<VectorIndexRecord>(chunks.Count);
            for (var offset = 0; offset < chunks.Count; offset += EmbeddingBatchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batch = chunks.Skip(offset).Take(EmbeddingBatchSize).ToArray();
                var embeddingInputs = batch.Select(chunk => sourceTitle + "\n" + chunk).ToArray();
                var vectors = await _embeddingProvider.EmbedAsync(embeddingInputs, cancellationToken).ConfigureAwait(false);
                if (vectors.Count != batch.Length)
                    throw new InvalidDataException("The local embedding provider returned a different number of vectors than inputs.");

                for (var itemIndex = 0; itemIndex < batch.Length; itemIndex++)
                {
                    newRecords.Add(new VectorIndexRecord
                    {
                        Id = ComputeChunkId(sourceId, _embeddingProvider.ModelId, offset + itemIndex, batch[itemIndex]),
                        SourceId = sourceId,
                        SourceTitle = sourceTitle,
                        ChunkIndex = offset + itemIndex,
                        Text = batch[itemIndex],
                        ModelId = _embeddingProvider.ModelId,
                        ModelDigest = digest,
                        Embedding = ValidateAndNormalizeVector(vectors[itemIndex]),
                        IndexedAt = indexedAt
                    });
                }
            }

            if (retained.Count + newRecords.Count > MaximumStoredChunks)
                throw new InvalidOperationException($"The local vector index is limited to {MaximumStoredChunks} chunks.");
            cancellationToken.ThrowIfCancellationRequested();
            _store.Save(retained.Concat(newRecords).ToArray());
            return newRecords.Count;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<VectorSearchResult>> SearchAsync(
        string query,
        bool explicitRetrievalConsent,
        int maximumResults = 5,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        if (!explicitRetrievalConsent)
            throw new UnauthorizedAccessException("Explicit consent is required before querying the local vector index.");
        query = (query ?? string.Empty).Trim();
        if (query.Length is < 1 or > MaximumQueryCharacters || query.Any(char.IsControl))
            throw new ArgumentOutOfRangeException(nameof(query));
        if (maximumResults is < 1 or > MaximumResults)
            throw new ArgumentOutOfRangeException(nameof(maximumResults));

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var records = _store.Load();
            if (records.Count == 0)
                return Array.Empty<VectorSearchResult>();

            var digest = await _embeddingProvider.GetInstalledModelDigestAsync(cancellationToken).ConfigureAwait(false);
            ValidateDigest(digest);
            EnsureIndexIdentity(records, _embeddingProvider.ModelId, digest);
            var queryVectors = await _embeddingProvider.EmbedAsync(new[] { query }, cancellationToken).ConfigureAwait(false);
            if (queryVectors.Count != 1)
                throw new InvalidDataException("The local embedding provider must return exactly one vector for one query.");
            var queryVector = ValidateAndNormalizeVector(queryVectors[0]);

            return records
                .Select(record =>
                {
                    var stored = ValidateAndNormalizeVector(record.Embedding);
                    if (stored.Length != queryVector.Length)
                        throw new InvalidDataException("The stored vector dimensions do not match the query model dimensions.");
                    return new VectorSearchResult(
                        record.SourceId,
                        record.SourceTitle,
                        record.ChunkIndex,
                        CosineSimilarity(queryVector, stored),
                        record.Text);
                })
                .OrderByDescending(result => result.Score)
                .ThenBy(result => result.SourceId, StringComparer.Ordinal)
                .ThenBy(result => result.ChunkIndex)
                .Take(maximumResults)
                .ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public void RemoveSource(string sourceId)
    {
        ThrowIfDisposed();
        sourceId = ValidateSourceId(sourceId);
        _gate.Wait();
        try
        {
            var retained = _store.Load()
                .Where(record => !string.Equals(record.SourceId, sourceId, StringComparison.Ordinal))
                .ToArray();
            _store.Save(retained);
        }
        finally { _gate.Release(); }
    }

    public void ClearAll()
    {
        ThrowIfDisposed();
        _gate.Wait();
        try { _store.Save(Array.Empty<VectorIndexRecord>()); }
        finally { _gate.Release(); }
    }

    public int GetIndexedChunkCount()
    {
        ThrowIfDisposed();
        _gate.Wait();
        try { return _store.Load().Count; }
        finally { _gate.Release(); }
    }

    public static IReadOnlyList<string> SplitIntoChunks(string text)
    {
        text = ValidateDocumentText(text);
        var chunks = new List<string>();
        var start = 0;
        while (start < text.Length)
        {
            var end = Math.Min(start + ChunkCharacters, text.Length);
            if (end < text.Length)
            {
                var boundary = text.LastIndexOfAny(
                    new[] { ' ', '\n', '\r', '\t', '.', '؟', '?', '!' },
                    end - 1,
                    end - start);
                if (boundary > start + ChunkCharacters / 2)
                    end = boundary;
            }

            var chunk = text[start..end].Trim();
            if (chunk.Length > 0)
                chunks.Add(chunk);
            if (chunks.Count > MaximumChunksPerSource)
                throw new InvalidOperationException($"A source may produce at most {MaximumChunksPerSource} chunks.");
            if (end >= text.Length)
                break;
            start = Math.Max(start + 1, end - ChunkOverlapCharacters);
        }
        return chunks;
    }

    public static double CosineSimilarity(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        if (left.Length == 0 || left.Length != right.Length)
            throw new ArgumentException("Cosine similarity requires equal non-empty vectors.");
        double dot = 0.0, leftNorm = 0.0, rightNorm = 0.0;
        for (var index = 0; index < left.Length; index++)
        {
            if (!float.IsFinite(left[index]) || !float.IsFinite(right[index]))
                throw new InvalidDataException("Cosine similarity does not accept non-finite vector values.");
            dot += (double)left[index] * right[index];
            leftNorm += (double)left[index] * left[index];
            rightNorm += (double)right[index] * right[index];
        }
        if (leftNorm <= 1e-20 || rightNorm <= 1e-20)
            throw new InvalidDataException("Cosine similarity does not accept zero-length vectors.");
        return Math.Clamp(dot / Math.Sqrt(leftNorm * rightNorm), -1.0, 1.0);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _gate.Wait();
        try
        {
            if (_disposed)
                return;
            _disposed = true;
            if (_embeddingProvider is IDisposable disposable)
                disposable.Dispose();
        }
        finally { _gate.Release(); }
    }

    private static void EnsureIndexIdentity(IReadOnlyList<VectorIndexRecord> records, string modelId, string digest)
    {
        foreach (var record in records)
        {
            if (!string.Equals(record.ModelId, modelId, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(record.ModelDigest, digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    "The installed embedding model differs from the model used by this index. Clear and rebuild the index explicitly; vectors from different model revisions must not be mixed.");
        }
    }

    private static float[] ValidateAndNormalizeVector(float[] vector)
    {
        if (vector is null || vector.Length is < 1 or > OllamaEmbeddingClient.MaximumEmbeddingDimensions)
            throw new InvalidDataException("The embedding vector has an invalid dimension count.");
        double normSquared = 0.0;
        foreach (var value in vector)
        {
            if (!float.IsFinite(value))
                throw new InvalidDataException("Embedding vectors must not contain NaN or infinity.");
            normSquared += (double)value * value;
        }
        if (normSquared <= 1e-20)
            throw new InvalidDataException("Embedding vectors must not be all zero.");
        var norm = Math.Sqrt(normSquared);
        return vector.Select(value => (float)(value / norm)).ToArray();
    }

    private static string ValidateSourceId(string sourceId)
    {
        sourceId = (sourceId ?? string.Empty).Trim();
        if (sourceId.Length is < 1 or > 128 || sourceId.Any(char.IsControl))
            throw new ArgumentException("A vector-index source ID must contain 1 to 128 printable characters.", nameof(sourceId));
        return sourceId;
    }

    private static string ValidateSourceTitle(string title)
    {
        title = (title ?? string.Empty).Trim();
        if (title.Length is < 1 or > 256 || title.Any(char.IsControl))
            throw new ArgumentException("A vector-index source title must contain 1 to 256 printable characters.", nameof(title));
        return title;
    }

    private static string ValidateDocumentText(string text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length is < 1 or > MaximumSourceCharacters)
            throw new ArgumentOutOfRangeException(nameof(text), $"A vector-index source must contain 1 to {MaximumSourceCharacters} characters.");
        return text;
    }

    private static string ComputeChunkId(string sourceId, string modelId, int index, string text)
    {
        var value = $"{sourceId}\n{modelId}\n{index.ToString(CultureInfo.InvariantCulture)}\n{text}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    private static void ValidateDigest(string digest)
    {
        if (string.IsNullOrWhiteSpace(digest) || !OllamaEmbeddingClient.IsSha256Digest(digest))
            throw new InvalidDataException("The Ollama embedding model digest is invalid.");
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(LocalVectorIndexService));
    }
}
