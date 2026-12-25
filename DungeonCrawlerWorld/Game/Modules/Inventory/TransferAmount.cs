namespace Game.Modules.Inventory;

/// <summary>How much of a stack or a currency a move takes: all of it, or an exact number of units.</summary>
/// <remarks>The default value is Whole. Resolved against what is held as the move is made (UnitsOf), so an exact amount of more units than are left takes what is there.</remarks>
public readonly record struct TransferAmount
{
    private readonly int _exactUnits;

    private TransferAmount(int exactUnits) => _exactUnits = exactUnits;

    public static TransferAmount Whole => default;

    /// <param name="units">At least 1.</param>
    public static TransferAmount Exactly(int units)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(units);
        return new TransferAmount(units);
    }

    /// <summary>The units taken from a stack of heldQuantity.</summary>
    public ushort UnitsOf(ushort heldQuantity) => (ushort)UnitsOf((int)heldQuantity);

    /// <summary>The units taken from a balance of heldQuantity.</summary>
    public int UnitsOf(int heldQuantity) => _exactUnits == 0 ? heldQuantity : System.Math.Min(_exactUnits, heldQuantity);

    public override string ToString() => _exactUnits == 0 ? nameof(Whole) : $"{nameof(Exactly)}({_exactUnits})";
}
