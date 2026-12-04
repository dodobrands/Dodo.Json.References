using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.ObjectPool;

namespace Dodo.Json.References;

internal sealed class ReferenceLease<T>
{
    public PoolingReferenceResolver Resolver { get; }
    public JsonTypeInfo<T> TypeInfo { get; }

    public ReferenceLease(
        JsonSerializerOptions baseOptions,
        Func<JsonSerializerOptions, JsonTypeInfo<T>> typeInfoFactory,
        IReadOnlyCollection<Type> inlineTypes)
    {
        Resolver = new PoolingReferenceResolver(inlineTypes);
        TypeInfo = typeInfoFactory(PooledReferenceHandler.CreateOptions(baseOptions, Resolver));
    }
}

internal sealed class ReferenceLeasePolicy<T>(
    JsonSerializerOptions baseOptions,
    Func<JsonSerializerOptions, JsonTypeInfo<T>> typeInfoFactory,
    IReadOnlyCollection<Type> inlineTypes): IPooledObjectPolicy<ReferenceLease<T>>
{
    // Snapshots: lazily created leases must not observe later mutations of the caller's options or types.
    private readonly JsonSerializerOptions _baseOptions = new(baseOptions);
    private readonly FrozenSet<Type> _inlineTypes = inlineTypes.ToFrozenSet();

    public ReferenceLease<T> Create()
        => new(_baseOptions, typeInfoFactory, _inlineTypes);

    public bool Return(ReferenceLease<T> lease)
    {
        lease.Resolver.Reset();
        return true;
    }
}
