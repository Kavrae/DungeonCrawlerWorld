using System.Runtime.CompilerServices;
using Engine.ECS.Properties;

namespace Engine.ECS.Components.Stores;

/// <summary> Sparse-set component storage for rare components, where a direct pool would waste index space. </summary>
/// <remarks> The entity index is paged (see EntityPages), so a pool costs the id ranges its holders fall in rather than the world's entity capacity; dense storage grows geometrically (see DenseCapacityGrowth). </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class PackedComponentPool<T> : IReadOnlyComponentPool<T>, IDescribedComponentPool, IEntityMembershipPool, IMemoryReportingComponentPool, IObservableComponentPool, IMembershipMaskedComponentPool where T : struct
{
    private readonly EntityPages<int> _denseIndexByEntity;
    private int[] _denseIndexToEntityIdMap;
    private T[] _denseComponents;
    private uint[] _denseVersions;
    private readonly MergeAction<T> _mergeImplementation;

    private int _count;

    /// <summary>Held by the single timer wheel driving this pool, if any -- see TimerWheelClaim for why there can only be one.</summary>
    private TimerWheelClaim _timerWheelClaim;

    /// <summary>How many write scopes on this pool are open; counted in Debug only, where a structural change while any is open throws.</summary>
    private int _openWriteScopes;

    /// <summary> The type of component stored in this pool. </summary>
    public Type ComponentType => typeof(T);

    /// <inheritdoc/>
    public IEntityAccessGuard? AccessGuard { get; set; }

    [System.Diagnostics.Conditional("DEBUG")]
    private void Guard(int entityId) => AccessGuard?.OnAccess(typeof(T), entityId);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int DenseIndexOf(int entityId)
    {
        Guard(entityId);
        return _denseIndexByEntity.Get(entityId);
    }


    private ComponentMembershipMasks? _membershipMasks;
    private int _membershipBit;

    /// <inheritdoc/>
    void IMembershipMaskedComponentPool.AttachMembershipMasks(ComponentMembershipMasks membershipMasks, int membershipBit)
    {
        _membershipMasks = membershipMasks;
        _membershipBit = membershipBit;
    }

    /// <summary> The number of components in the pool. </summary>
    public int Count => _count;

    /// <summary> Estimated bytes across the entity index's allocated pages plus the dense _denseComponents/_denseIndexToEntityIdMap/_denseVersions arrays. </summary>
    public long EstimatedBytes =>
        _denseIndexByEntity.EstimatedBytes +
        (long)_denseComponents.Length * (Unsafe.SizeOf<T>() + sizeof(int) + sizeof(uint));

    /// <summary> A read-only span of the components in the pool, packed contiguously by dense index. </summary>
    public ReadOnlySpan<T> Components => new(_denseComponents, 0, _count);

    /// <summary> A read-only span of the entity id owning each component in <see cref="Components"/>, at the same dense index. </summary>
    public ReadOnlySpan<int> EntityIds => new(_denseIndexToEntityIdMap, 0, _count);

    /// <summary> A read-only span of the version for each component in <see cref="Components"/>, at the same dense index. </summary>
    public ReadOnlySpan<uint> Versions => new(_denseVersions, 0, _count);

    /// <summary> Fired at the end of Add (including Merge's fallback-to-Add path) and Remove. </summary>
    /// <remarks>
    /// Lets consumers (e.g. EntityStripeSet) maintain an entityId-keyed view of this pool's
    /// membership that stays correct across Remove's swap-with-last dense-index reshuffling,
    /// instead of re-deriving membership from live dense indices, which are not stable
    /// identifiers for an entity across time under churn.
    /// </remarks>
    public event Action<int>? EntityAdded;

    /// <inheritdoc cref="EntityAdded"/>
    public event Action<int>? EntityRemoved;

    /// <summary>
    /// Fired after every write to a component -- (entityId, denseIndex) -- at exactly the
    /// points the pool bumps that component's version: Add, Merge, TrySet, TryUpdate,
    /// SetByDenseIndex, UpdateByDenseIndex and the end of every write scope. Not fired by Remove.
    /// Subscribing throws unless the pool is Observed (see ComponentChangeObservation).
    /// </summary>
    /// <remarks>
    /// Lets a consumer react to *every* change without each writer having to remember to tell it
    /// -- the TimerWheel uses this to schedule a ticking countdown whenever its deadline is written,
    /// wherever that write happens. A pool nobody observes pays one null check per write.
    /// The handler must not add to or remove from this pool.
    /// </remarks>
    public event Action<int, int>? ComponentChanged
    {
        add
        {
            ThrowIfUnobserved();
            _componentChanged += value;
        }
        remove => _componentChanged -= value;
    }

    /// <summary>Fired before a component is removed -- (entityId, denseIndex) -- while it can still be read. Subscribing throws unless the pool is Observed.</summary>
    /// <remarks>Raised by Remove, including RemoveAllComponents'. A handler may read the component and write other pools. It may remove another entity's component from this one (a relationship's unlink handler destroying an entity), which can move denseIndex, but must not add to it.</remarks>
    public event Action<int, int>? ComponentRemoving
    {
        add
        {
            ThrowIfUnobserved();
            _componentRemoving += value;
        }
        remove => _componentRemoving -= value;
    }

    /// <summary>Whether ComponentChanged and ComponentRemoving can be subscribed to, fixed while the build registers components.</summary>
    public ComponentChangeObservation Observation { get; private set; }

    /// <summary>Makes the pool Observed: ComponentManager.ObserveChanges, while components are being registered.</summary>
    void IObservableComponentPool.MarkObserved() => Observation = ComponentChangeObservation.Observed;

    private Action<int, int>? _componentChanged;
    private Action<int, int>? _componentRemoving;

    /// <summary> Initializes a new instance of the <see cref="PackedComponentPool{T}"/> class with the specified capacities and merge implementation. </summary>
    /// <param name="entityCapacity">The entity id space the entity index's page table starts out covering; ids beyond it grow it on demand.</param>
    /// <param name="initialCapacity">The initial dense storage size.</param>
    /// <param name="mergeImplementation">Determines how two instances of a component should be merged together.</param>
    /// <param name="observation">Whether the pool's changes can be observed; always Observed for an IScheduledTimer component.</param>
    public PackedComponentPool(int entityCapacity, int initialCapacity, MergeAction<T> mergeImplementation, ComponentChangeObservation observation = ComponentChangeObservation.Unobserved)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(entityCapacity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(initialCapacity);
        ArgumentNullException.ThrowIfNull(mergeImplementation);

        _denseIndexByEntity = new EntityPages<int>(entityCapacity, empty: -1);

        _denseComponents = new T[initialCapacity];
        _denseVersions = new uint[initialCapacity];
        _denseIndexToEntityIdMap = new int[initialCapacity];

        _mergeImplementation = mergeImplementation;
        _count = 0;
        Observation = typeof(IScheduledTimer).IsAssignableFrom(typeof(T))
            ? ComponentChangeObservation.Observed
            : observation;
    }

    [System.Diagnostics.Conditional("DEBUG")]
    private void BeginWriteScope() => _openWriteScopes++;

    [System.Diagnostics.Conditional("DEBUG")]
    private void EndWriteScope() => _openWriteScopes--;

    [System.Diagnostics.Conditional("DEBUG")]
    private void ThrowIfWriteScopeOpen()
    {
        if (_openWriteScopes != 0)
        {
            ComponentPoolThrows.StructuralChangeDuringWrite<T>();
        }
    }

    private void ThrowIfUnobserved()
    {
        if (Observation != ComponentChangeObservation.Observed)
        {
            ComponentPoolThrows.Unobserved<T>();
        }
    }

    /// <summary> Grows the entity index's page table to cover the new entity capacity. Allocates no pages. </summary>
    /// <param name="newMaximumEntityCount">The new entity capacity.</param>
    public void Resize(int newMaximumEntityCount)
    {
        ThrowIfWriteScopeOpen();
        _denseIndexByEntity.EnsureCapacity(newMaximumEntityCount);
    }

    /// <summary>Claims this pool as the source for one PackedTimerWheel, throwing if a wheel already drives it.</summary>
    /// <remarks>Called by the wheel's constructor. See TimerWheelClaim.</remarks>
    internal void ClaimForTimerWheel() => _timerWheelClaim.Claim(typeof(T));

    /// <summary> Adds a component to the pool for the specified entity. </summary>
    /// <param name="entityId">The ID of the entity to add the component to.</param>
    /// <param name="newComponent">The component to add.</param>
    public void Add(int entityId, T newComponent)
    {
        Guard(entityId);
        ThrowIfWriteScopeOpen();
        if (_denseIndexByEntity.Get(entityId) >= 0)
        {
            ComponentPoolThrows.DuplicateComponent<T>(entityId);
        }

        EnsureDenseCapacityForOneMore();

        _denseComponents[_count] = newComponent;
        _denseIndexToEntityIdMap[_count] = entityId;
        _denseIndexByEntity.Claim(entityId) = _count;
        _denseVersions[_count] = 1;
        _count++;
        _membershipMasks?.Set(entityId, _membershipBit);

        EntityAdded?.Invoke(entityId);
        _componentChanged?.Invoke(entityId, _count - 1);
    }

    /// <summary> Merges a component with the existing component for the specified entity. </summary>
    /// <remarks>If the entity does not have a component of this type, it will be added instead.
    /// The merge implementation defines how this component should handle each property.</remarks>
    /// <param name="entityId">The ID of the entity to merge the component with.</param>
    /// <param name="newComponent">The component to merge.</param>
    public void Merge(int entityId, T newComponent)
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex >= 0)
        {
            _mergeImplementation(ref _denseComponents[denseIndex], newComponent);
            MarkChanged(denseIndex);
            return;
        }

        Add(entityId, newComponent);
    }

    /// <summary>True if the specified entity has a component of this type</summary>
    /// <param name="entityId">The ID of the entity to check.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Has(int entityId) => DenseIndexOf(entityId) >= 0;

    /// <summary>Attempts to get a readonly reference to the component for the specified entity.</summary>
    /// <param name="entityId">The ID of the entity to check.</param>
    /// <param name="component">Stores a readonly reference to the component if the entity has one, or the default value if not.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetReadonly(int entityId, out T component)
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex < 0)
        {
            component = default;
            return false;
        }

        component = _denseComponents[denseIndex];
        return true;
    }

    /// <summary>The entity's current dense index, or -1 if it has no component here.</summary>
    /// <remarks>Valid only until the next Remove from this pool (swap-with-last reshuffles dense indices) -- look it up, use it, drop it.</remarks>
    public int GetDenseIndex(int entityId) => DenseIndexOf(entityId);

    /// <summary>GetDenseIndex without telling the access guard: for a timer wheel checking whether a scheduled entity still holds its timer, which is bookkeeping, not a read of the entity.</summary>
    internal int GetDenseIndexUnguarded(int entityId) => _denseIndexByEntity.Get(entityId);

    /// <summary>Gets a readonly reference to the component for the specified entity.</summary>
    /// <param name="entityId">The ID of the entity to check.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly T GetReadonly(int entityId)
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex < 0)
        {
            ComponentPoolThrows.MissingComponent<T>(entityId);
        }

        return ref _denseComponents[denseIndex];
    }

    /// <inheritdoc/>
    public ComponentPropertyTable? PropertyTable => ComponentPropertyAccessOf<T>.Access?.Table;

    /// <inheritdoc/>
    public int ReadProperties(int entityId, ComponentPropertyVisitor visitor) => ReadInstanceProperties(entityId, 0, visitor) ? 1 : 0;

    /// <inheritdoc/>
    public bool ReadInstanceProperties(int entityId, int instance, ComponentPropertyVisitor visitor)
    {
        var denseIndex = instance == 0 ? DenseIndexOf(entityId) : -1;
        return denseIndex >= 0 && ComponentPropertyPoolAccess.ReadInstance(in _denseComponents[denseIndex], 0, _denseVersions[denseIndex], visitor);
    }

    /// <inheritdoc/>
    public bool WriteProperty(int entityId, int instance, ReadOnlySpan<int> path, in ComponentPropertyValue value, out string? refusal)
    {
        var denseIndex = instance == 0 ? DenseIndexOf(entityId) : -1;
        if (denseIndex < 0)
        {
            refusal = ComponentPropertyRefusals.NoSuchInstance;
            return false;
        }

        refusal = ComponentPropertyPoolAccess.TryEdit(in _denseComponents[denseIndex], path, in value, out var edited)
            ?? PropertyWriteOwner?.BeginWrite(entityId, in edited);
        if (refusal is not null)
        {
            return false;
        }

        try
        {
            using var write = WriteByDenseIndex(denseIndex);
            write.Value = edited;
        }
        finally
        {
            PropertyWriteOwner?.EndWrite();
        }

        return true;
    }

    /// <inheritdoc/>
    public string? Restore(int entityId, IReadOnlyList<IReadOnlyList<ComponentPropertyLeaf>> instances)
    {
        if (DenseIndexOf(entityId) >= 0)
        {
            return $"{typeof(T).Name}: entity {entityId} already holds one, and a restore starts from none.";
        }

        var refusal = ComponentPropertyRestoring.TryBuildOne<T>(instances, out var built)
            ?? PropertyWriteOwner?.BeginWrite(entityId, in built);
        if (refusal is not null)
        {
            return refusal;
        }

        try
        {
            Add(entityId, built);
        }
        finally
        {
            PropertyWriteOwner?.EndWrite();
        }

        return null;
    }

    /// <summary>The pool's owner, asked about a component a table write or restore would store before it is stored: a relationship sets itself on its links, so a link it would refuse is never written and one it allows is checked once.</summary>
    internal IComponentPropertyWriteOwner<T>? PropertyWriteOwner { get; set; }

    /// <inheritdoc/>
    public bool HoldsSeveralPerEntity => false;

    /// <inheritdoc/>
    public int CopyInstanceVersions(int entityId, List<uint> destination)
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex < 0)
        {
            return 0;
        }

        destination.Add(_denseVersions[denseIndex]);
        return 1;
    }

    /// <inheritdoc/>
    public int? TimerKeyOf(int entityId, int instance) => null;

    /// <inheritdoc/>
    public bool TryFindInstanceByTimerKey(int entityId, int timerKey, out int instance)
    {
        instance = -1;
        return false;
    }

    /// <inheritdoc/>
    public object? ValueOf(int entityId, int instance)
    {
        var denseIndex = instance == 0 ? DenseIndexOf(entityId) : -1;
        return denseIndex < 0 ? null : _denseComponents[denseIndex];
    }

    /// <inheritdoc/>
    public bool TryFindInstanceHolding(int entityId, int preferredInstance, object value, out int instance)
    {
        instance = 0;
        var denseIndex = DenseIndexOf(entityId);
        return value is T held && denseIndex >= 0 && EqualityComparer<T>.Default.Equals(_denseComponents[denseIndex], held);
    }

    /// <summary>Gets the version of the component for the specified entity.</summary>
    /// <param name="entityId">The ID of the entity to check.</param>
    /// <returns>The version of the component.</returns>
    public uint GetVersion(int entityId)
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex < 0)
        {
            ComponentPoolThrows.MissingComponent<T>(entityId);
        }

        return _denseVersions[denseIndex];
    }

    /// <summary>Attempts to set the component for the specified entity if it already has one.</summary>
    /// <param name="entityId">The ID of the entity to check.</param>
    /// <param name="value">The value to set.</param>
    /// <returns>True if the component was set, false otherwise.</returns>
    public bool TrySet(int entityId, T value)
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex < 0)
        {
            return false;
        }

        _denseComponents[denseIndex] = value;
        MarkChanged(denseIndex);
        return true;
    }

    /// <summary>Applies updater to the entity's component in place, if it has one.</summary>
    /// <param name="entityId">The ID of the entity to check.</param>
    /// <param name="updater">The change to apply.</param>
    /// <returns>True if the component was updated, false otherwise.</returns>
    public bool TryUpdate<TUpdater>(int entityId, TUpdater updater) where TUpdater : unmanaged, IComponentUpdater<T>
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex < 0)
        {
            return false;
        }

        updater.Update(ref _denseComponents[denseIndex]);
        MarkChanged(denseIndex);
        return true;
    }

    /// <summary>Opens a write to the entity's component, which must exist; disposing it versions and observes the write.</summary>
    /// <param name="entityId">The ID of the entity whose component is written.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PackedComponentWrite<T> Write(int entityId)
    {
        var denseIndex = DenseIndexOf(entityId);
        if (denseIndex < 0)
        {
            ComponentPoolThrows.MissingComponent<T>(entityId);
        }

        return WriteByDenseIndex(denseIndex);
    }

    /// <summary>Opens a write to the entity's component if it has one; the scope is not Found, and its Dispose does nothing, if it hasn't.</summary>
    /// <param name="entityId">The ID of the entity whose component is written.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PackedComponentWrite<T> TryWrite(int entityId)
    {
        var denseIndex = DenseIndexOf(entityId);
        return denseIndex < 0 ? default : WriteByDenseIndex(denseIndex);
    }

    /// <summary>Opens a write to the component at the given dense index; disposing it versions and observes the write.</summary>
    /// <param name="denseIndex">The dense index of the component.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public PackedComponentWrite<T> WriteByDenseIndex(int denseIndex)
    {
        BeginWriteScope();
        return new PackedComponentWrite<T>(this, ref _denseComponents[denseIndex], denseIndex);
    }

    /// <summary>A write scope's end: the scope closes before observers hear of the write, so they may change the pool.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void EndWrite(int denseIndex)
    {
        EndWriteScope();
        MarkChanged(denseIndex);
    }

    /// <summary>Mutable access that neither versions nor observes the write: for a timer wheel's own claim marks, which its ComponentChanged handler must not see.</summary>
    internal ref T GetByDenseIndexUnobserved(int denseIndex) => ref _denseComponents[denseIndex];

    /// <summary> Gets a readonly reference to the component by its dense index. </summary>
    /// <param name="denseIndex">The dense index of the component.</param>
    /// <returns>A readonly reference to the component.</returns>
    public ref readonly T GetReadonlyByDenseIndex(int denseIndex) => ref _denseComponents[denseIndex];

    /// <summary> Gets the owning entity id of the component at the given dense index. </summary>
    /// <param name="denseIndex">The dense index of the component.</param>
    /// <returns>The owning entity's ID.</returns>
    public int GetEntityIdByDenseIndex(int denseIndex) => _denseIndexToEntityIdMap[denseIndex];

    /// <summary> Gets the version of the component at the given dense index. </summary>
    /// <param name="denseIndex">The dense index of the component.</param>
    /// <returns>The version of the component.</returns>
    public uint GetVersionByDenseIndex(int denseIndex) => _denseVersions[denseIndex];

    /// <summary> Sets the component at the given dense index. </summary>
    /// <param name="denseIndex">The dense index of the component.</param>
    /// <param name="value">The value to set.</param>
    public void SetByDenseIndex(int denseIndex, T value)
    {
        _denseComponents[denseIndex] = value;
        MarkChanged(denseIndex);
    }

    /// <summary> Applies updater to the component at the given dense index, in place. </summary>
    /// <param name="denseIndex">The dense index of the component.</param>
    /// <param name="updater">The change to apply.</param>
    public void UpdateByDenseIndex<TUpdater>(int denseIndex, TUpdater updater) where TUpdater : unmanaged, IComponentUpdater<T>
    {
        updater.Update(ref _denseComponents[denseIndex]);
        MarkChanged(denseIndex);
    }

    /// <summary>Every write's single exit: bumps the version and tells ComponentChanged observers. Add sets version 1 itself and fires ComponentChanged directly.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void MarkChanged(int denseIndex)
    {
        _denseVersions[denseIndex]++;
        _componentChanged?.Invoke(_denseIndexToEntityIdMap[denseIndex], denseIndex);
    }

    /// <summary>Removes the component for the specified entity if it exists.</summary>
    /// <remarks>Swaps the last dense slot into the freed one to keep dense storage contiguous, then re-patches the moved entity's own index mapping -- see MultiComponentPool.RemoveDenseIndexInternal for the same approach with an added linked-chain relink step.</remarks>
    /// <param name="entityId">The ID of the entity to check.</param>
    /// <returns>True if the component was removed, false otherwise.</returns>
    public bool Remove(int entityId)
    {
        ThrowIfWriteScopeOpen();
        var denseIndex = _denseIndexByEntity.Get(entityId);
        if (denseIndex < 0)
        {
            return false;
        }

        if (_componentRemoving is { } componentRemoving)
        {
            componentRemoving(entityId, denseIndex);

            denseIndex = _denseIndexByEntity.Get(entityId);
            if (denseIndex < 0)
            {
                return true;
            }
        }

        var lastDenseIndex = _count - 1;

        if (denseIndex != lastDenseIndex)
        {
            var movedEntityId = _denseIndexToEntityIdMap[lastDenseIndex];

            _denseComponents[denseIndex] = _denseComponents[lastDenseIndex];
            _denseIndexToEntityIdMap[denseIndex] = movedEntityId;
            _denseVersions[denseIndex] = _denseVersions[lastDenseIndex];

            _denseIndexByEntity.GetExisting(movedEntityId) = denseIndex;
        }

        _denseIndexByEntity.Release(entityId);

        if (RuntimeHelpers.IsReferenceOrContainsReferences<T>())
        {
            _denseComponents[lastDenseIndex] = default;
        }

        _count--;
        _membershipMasks?.Clear(entityId, _membershipBit);

        EntityRemoved?.Invoke(entityId);

        return true;
    }

    /// <inheritdoc/>
    public void ReserveDenseCapacity(int minimumCount)
    {
        ThrowIfWriteScopeOpen();
        if (minimumCount > _denseComponents.Length)
        {
            GrowDenseTo(minimumCount);
        }
    }

    /// <summary> Grows dense storage (see DenseCapacityGrowth) if it's currently full. </summary>
    private void EnsureDenseCapacityForOneMore()
    {
        if (_count < _denseComponents.Length)
        {
            return;
        }

        GrowDenseTo(DenseCapacityGrowth.Next(_denseComponents.Length));
    }

    /// <remarks>Slots at or past Count are never read, so neither growth nor removal resets them.</remarks>
    private void GrowDenseTo(int newSize)
    {
        Array.Resize(ref _denseComponents, newSize);
        Array.Resize(ref _denseIndexToEntityIdMap, newSize);
        Array.Resize(ref _denseVersions, newSize);
    }
}
