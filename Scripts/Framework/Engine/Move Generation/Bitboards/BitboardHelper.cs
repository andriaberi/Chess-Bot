namespace Chess.Engine;

class BitboardHelper {
    public static Bitboard GetBitAt(int index) => new Bitboard(1UL << index);
}