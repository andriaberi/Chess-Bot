namespace Chess.Bot;

using Chess.API;
using Chess.ChessEngine;

static class TranspositionTable {
    private static readonly int TableSize = 1 << 20; // ~1 million entries
    private static readonly HashEntry[] table = new HashEntry[TableSize];

    public static HashEntry GetEntry(ulong zobristKey) =>
        table[zobristKey % (ulong) TableSize];

    public static void StoreEntry(ulong zobristKey, HashEntry entry) =>
        table[zobristKey % (ulong) TableSize] = entry;

    // Try to retrieve an entry and check if it matches the given Zobrist key
    public static bool TryProbe(ulong zobristKey, out HashEntry entry) {
        int index = (int) (zobristKey % (ulong) TableSize);
        entry = table[index];
        return entry.key == zobristKey;
    }

    public static void RecordHash(Board board, int depth, int value, int flag, Move move, int ply) {
        HashEntry entry = new() {
            key = board.ZobristKey,
            depth = depth,
            value = ToStored(value, ply),
            flag = flag,
            move = move
        };

        StoreEntry(board.ZobristKey, entry);
    }

    // Probe for a previously stored evaluation and use it if valid
    public static int? ProbeHash(Board board, int depth, int alpha, int beta, int ply) {
        if (!TryProbe(board.ZobristKey, out HashEntry entry) || entry.depth < depth) return null;

        int value = FromStored(entry.value, ply);
        return entry.flag switch {
            HashFlag.EXACT => value,
            HashFlag.ALPHA when value <= alpha => alpha,
            HashFlag.BETA when value >= beta => beta,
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
        for (int i = 0; i < TableSize; i++) {
            table[i] = new HashEntry {
                key = 0,
                depth = -1,
                flag = -1,
                value = 0,
                move = Move.NullMove
            };
        }
    }
}

// Represents a stored evaluation in the transposition table
struct HashEntry {
    public ulong key;
    public int depth;
    public int flag;     // HashFlag: EXACT, ALPHA or BETA bound
    public int value;
    public Move move;    // Best move from this position
}

static class HashFlag {
    public const int EXACT = 0;
    public const int ALPHA = 1;
    public const int BETA = 2;
}
