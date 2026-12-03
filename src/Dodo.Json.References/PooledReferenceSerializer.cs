using System.IO.Pipelines;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.ObjectPool;

namespace Dodo.Json.References;

/// <summary>Create one instance per (base options, type) pair and reuse it; each lease pins a warm type-info graph.</summary>
public sealed class PooledReferenceSerializer<T>
{
    private readonly ObjectPool<ReferenceLease<T>> _pool;

    /// <summary>The per-lease type info comes from the options' own resolver; use the factory overload to pin a context.</summary>
    public PooledReferenceSerializer(JsonSerializerOptions baseOptions, int? maxRetained = null)
        : this(baseOptions, DefaultTypeInfo, maxRetained)
    {
    }

    /// <remarks>Base options are snapshotted — later mutations are not observed; the first lease is built eagerly (fail-fast).</remarks>
    public PooledReferenceSerializer(
        JsonSerializerOptions baseOptions,
        Func<JsonSerializerOptions, JsonTypeInfo<T>> typeInfoFactory,
        int? maxRetained = null)
        : this(baseOptions, typeInfoFactory, [], maxRetained)
    {
    }

    /// <summary>Instances of <paramref name="inlineTypes"/> (exact runtime type) are written in full at every occurrence and never as <c>$ref</c>.</summary>
    public PooledReferenceSerializer(JsonSerializerOptions baseOptions, IReadOnlyCollection<Type> inlineTypes, int? maxRetained = null)
        : this(baseOptions, DefaultTypeInfo, inlineTypes, maxRetained)
    {
    }

    /// <inheritdoc cref="PooledReferenceSerializer{T}(JsonSerializerOptions, IReadOnlyCollection{Type}, int?)"/>
    public PooledReferenceSerializer(
        JsonSerializerOptions baseOptions,
        Func<JsonSerializerOptions, JsonTypeInfo<T>> typeInfoFactory,
        IReadOnlyCollection<Type> inlineTypes,
        int? maxRetained = null)
    {
        _pool = ObjectPoolFactory.Create(new ReferenceLeasePolicy<T>(baseOptions, typeInfoFactory, inlineTypes), maxRetained);
        _pool.Return(_pool.Get());
    }

    /// <summary>Serializes <paramref name="payload"/> to <paramref name="output"/> with every <c>$id</c>/<c>$ref</c> rewritten to an RFC 6901 JSON Pointer.</summary>
    public async Task SerializeWithPointers(T payload, Stream output, CancellationToken ct = default)
    {
        var lease = _pool.Get();
        try
        {
            await JsonReferenceTransformer.SerializeWithPointers(payload, output, lease.TypeInfo, ct).ConfigureAwait(false);
        }
        finally
        {
            _pool.Return(lease);
        }
    }

    /// <summary>Serializes <paramref name="payload"/> to <paramref name="output"/> with every <c>$id</c>/<c>$ref</c> rewritten to an RFC 6901 JSON Pointer.</summary>
    /// <remarks>Standalone <see cref="Pipe"/> callers must call <see cref="PipeWriter.Complete"/> afterwards; ASP.NET Core completes <c>HttpResponse.BodyWriter</c> itself.</remarks>
    public async Task SerializeWithPointers(T payload, PipeWriter output, CancellationToken ct = default)
    {
        var lease = _pool.Get();
        try
        {
            await JsonReferenceTransformer.SerializeWithPointers(payload, output, lease.TypeInfo, ct).ConfigureAwait(false);
        }
        finally
        {
            _pool.Return(lease);
        }
    }

    private static JsonTypeInfo<T> DefaultTypeInfo(JsonSerializerOptions options)
        => (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));
}