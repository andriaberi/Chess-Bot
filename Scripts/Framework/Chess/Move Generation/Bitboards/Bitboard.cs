namespace Chess.ChessEngine;

using System.Numerics;

// A struct, so bitboard operations don't allocate
struct Bitboard {
    public ulong Value;

    public Bitboard(ulong value) {
        this.Value = value;
    }

    public void SetBit(int index) => Value |= 1UL << index;
    public void ClearBit(int index) => Value &= ~(1UL << index);

    // For example 1236 is 10011010100 in binary 
    // The result of the function will be 2, because rightmost bit that is 1 is at index 2
    public int FirstBit => BitOperations.TrailingZeroCount(Value);

    public bool IsEmpty => Value == 0;
    public bool Contains(int index) => (Value & (1UL << index)) != 0;

    public static Bitboard operator |(Bitboard a, Bitboard b) => new Bitboard(a.Value | b.Value);
    public static Bitboard operator &(Bitboard a, Bitboard b) => new Bitboard(a.Value & b.Value);
    public static Bitboard operator ^(Bitboard a, Bitboard b) => new Bitboard(a.Value ^ b.Value);
    public static Bitboard operator ~(Bitboard a) => new Bitboard(~a.Value);
    public static Bitboard operator <<(Bitboard a, int shift) => new Bitboard(a.Value << shift);
    public static Bitboard operator >>(Bitboard a, int shift) => new Bitboard(a.Value >> shift);
    public static Bitboard operator *(Bitboard a, Bitboard b) => new Bitboard(a.Value * b.Value);

    public static Bitboard operator +(Bitboard a, Bitboard b) => new Bitboard(a.Value + b.Value);
    public static Bitboard operator -(Bitboard a, Bitboard b) => new Bitboard(a.Value - b.Value);

    public static bool operator ==(Bitboard a, Bitboard b) => a.Value == b.Value;
    public static bool operator !=(Bitboard a, Bitboard b) => a.Value != b.Value;
    public override bool Equals(object? obj) => obj is Bitboard other && Value == other.Value;
    public override int GetHashCode() => Value.GetHashCode();

    public static readonly Bitboard Null = new Bitboard(0);

    // Counts the number of bits that are set to 1
    // 100101011101010 -> 8
    public int Count() => BitOperations.PopCount(Value);
}

