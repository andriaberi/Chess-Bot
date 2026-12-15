namespace Chess.Bot;

using Chess.API;
using Chess.Engine;

static class TranspositionTable {
    private static readonly int tableSize = 1 << 20; // ~1 million entries
    private static readonly HashEntry[] table = new HashEntry[tableSize];

    public static HashEntry GetEntry(ulong zobristKey) =>
        table[zobristKey % (ulong) tableSize];

    public static void StoreEntry(ulong zobristKey, HashEntry entry) =>
        table[zobristKey % (ulong) tableSize] = entry;

    // Try to retrieve an entry and check if it matches the given Zobrist key
    public static bool TryProbe(ulong zobristKey, out HashEntry entry) {
        int index = (int) (zobristKey % (ulong) tableSize);
        entry = table[index];
        return entry.Key == zobristKey;
    }

    public static void RecordHash(Board board, int depth, int value, int flag, Move move, int ply) {
        HashEntry entry = new() {
            Key = board.ZobristKey,
            Depth = depth,
            Value = ToStored(value, ply),
            Flag = flag,
            Move = move
        };

        StoreEntry(board.ZobristKey, entry);
    }

    // Probe for a previously stored evaluation and use it if valid
    public static int? ProbeHash(Board board, int depth, int alpha, int beta, int ply) {
        if (!TryProbe(board.ZobristKey, out HashEntry entry) || entry.Depth < depth) return null;

        int value = FromStored(entry.Value, ply);
        return entry.Flag switch {
            HashFlag.Exact => value,
            HashFlag.Alpha when value <= alpha => alpha,
            HashFlag.Beta when value >= beta => beta,
            _ => null
        };
    }

    // Mate scores count plies from the root, but the same position can be reached at a different ply,
    // so they are stored counted from the position itself and converted back when read
    static int ToStored(int value, int ply) {
        if (!Bot.IsMateScore(value)) return value;
        return value > 0 ? value + ply : value - ply;
    }

    static int FromStored(int value, int ply) {
        if (!Bot.IsMateScore(value)) return value;
        return value > 0 ? value - ply : value + ply;
    }

    public static void Clear() {
        for (int i = 0; i < tableSize; i++) {
            table[i] = new HashEntry {
                Key = 0,
                Depth = -1,
                Flag = -1,
                Value = 0,
                Move = Move.NullMove
            };
        }
    }
}

// Represents a stored evaluation in the transposition table
struct HashEntry {
    public ulong Key;
    public int Depth;
    public int Flag;     // HashFlag: Exact, Alpha or Beta bound
    public int Value;
    public Move Move;    // Best move from this position
}

static class HashFlag {
    public const int Exact = 0;
    public const int Alpha = 1;
    public const int Beta = 2;
}
