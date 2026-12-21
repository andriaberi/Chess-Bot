namespace Chess.Bot;

using System.Numerics;
using Chess.API;
using Chess.Engine;

class Evaluation {
    // The values of the pieces, in centipawns, used to order moves; the evaluation uses the tapered values below
    public const int Pawn = 100;
    public const int Knight = 300;
    public const int Bishop = 330;
    public const int Rook = 500;
    public const int Queen = 900;

    private const float EndgameMaterialStart = 2 * Rook + Bishop + Knight;

    // Every term has a middlegame and an endgame value, blended by the phase: 24 with all pieces on the board,
    // down to 0 with only kings and pawns. Indexed by piece type (Pawn = 1 ... King = 6)
    private static readonly int[] PhaseWeight = { 0, 0, 1, 1, 2, 4, 0 };
    private const int MaxPhase = 24;

    // Pawn structure and bishop pair, in centipawns (middlegame, endgame); passed pawns by rank from their own side
    private static readonly int[] PassedMg = { 0, 0, 5, 10, 20, 35, 60, 0 };
    private static readonly int[] PassedEg = { 0, 10, 15, 25, 45, 75, 120, 0 };
    private const int DoubledMg = -10, DoubledEg = -20;
    private const int IsolatedMg = -10, IsolatedEg = -15;
    private const int BishopPairMg = 30, BishopPairEg = 50;

    private static readonly ulong[] FileMask = new ulong[8];
    private static readonly ulong[] AdjacentFilesMask = new ulong[8];
    // Squares in front of a pawn on its own and the adjacent files: no enemy pawn there makes it passed
    private static readonly ulong[,] PassedMask = new ulong[2, 64]; // [0 = white, 1 = black, square]

    static Evaluation() {
        for (int file = 0; file < 8; file++) FileMask[file] = 0x0101010101010101UL << file;
        for (int file = 0; file < 8; file++)
            AdjacentFilesMask[file] = (file > 0 ? FileMask[file - 1] : 0) | (file < 7 ? FileMask[file + 1] : 0);

        for (int square = 0; square < 64; square++) {
            int file = square % 8, rank = square / 8;
            ulong files = FileMask[file] | AdjacentFilesMask[file];
            ulong above = rank == 7 ? 0 : ~0UL << (8 * (rank + 1));
            ulong below = rank == 0 ? 0 : ~0UL >> (8 * (8 - rank));
            PassedMask[0, square] = files & above;
            PassedMask[1, square] = files & below;
        }
    }

    // The evaluation consists of:
    // 1. Material and piece-square tables (PeSTO), blended from middlegame to endgame values by the phase
    // 2. Pawn structure (passed, doubled and isolated pawns) and the bishop pair
    // 3. Mop-up: when far ahead in the endgame, the losing king is driven to the edge and the winning king follows it
    public static int Evaluate(Board board) {
        int mg = 0, eg = 0, phase = 0;

        for (int type = Piece.Pawn; type <= Piece.King; type++) {
            for (int side = 0; side < 2; side++) {
                bool isWhite = side == 0;
                int sign = isWhite ? 1 : -1;
                ulong bits = (board.Type[type] & board.Color[isWhite]).Value;
                while (bits != 0) {
                    int square = BitOperations.TrailingZeroCount(bits);
                    bits &= bits - 1;
                    int index = isWhite ? square ^ 56 : square; // The tables are written from white's view, a8 first
                    mg += sign * (MgValue[type] + MgTable[type][index]);
                    eg += sign * (EgValue[type] + EgTable[type][index]);
                    phase += PhaseWeight[type];
                }
            }
        }

        for (int side = 0; side < 2; side++) {
            bool isWhite = side == 0;
            int sign = isWhite ? 1 : -1;
            var (pawnMg, pawnEg) = PawnStructure(board, isWhite);
            mg += sign * pawnMg;
            eg += sign * pawnEg;

            if ((board.Type[Piece.Bishop] & board.Color[isWhite]).Count() >= 2) {
                mg += sign * BishopPairMg;
                eg += sign * BishopPairEg;
            }
        }

        phase = Math.Min(phase, MaxPhase);
        int eval = (mg * phase + eg * (MaxPhase - phase)) / MaxPhase;

        int whitePieces = CalculateMaterial(board, true, pawns: false), blackPieces = CalculateMaterial(board, false, pawns: false);
        int whiteMaterial = whitePieces + (board.Type[Piece.Pawn] & board.Color[true]).Count() * Pawn;
        int blackMaterial = blackPieces + (board.Type[Piece.Pawn] & board.Color[false]).Count() * Pawn;
        eval += MopUp(board, true, whiteMaterial, blackMaterial, blackPieces);
        eval -= MopUp(board, false, blackMaterial, whiteMaterial, whitePieces);

        // Being ahead is worth nothing to a side that can't force mate, e.g. K+B vs K or K+B vs K+N
        if (eval > 0 && !CanForceMate(board, true)) eval = 0;
        if (eval < 0 && !CanForceMate(board, false)) eval = 0;

        // Since we are evaluating the board from the white's perspective, we need to negate the value if it's black
        return eval * (board.IsWhiteTurn ? 1 : -1);
    }

    private static (int Mg, int Eg) PawnStructure(Board board, bool isWhite) {
        ulong pawns = (board.Type[Piece.Pawn] & board.Color[isWhite]).Value;
        ulong enemyPawns = (board.Type[Piece.Pawn] & board.Color[!isWhite]).Value;
        int mg = 0, eg = 0;

        for (int file = 0; file < 8; file++) {
            int onFile = BitOperations.PopCount(pawns & FileMask[file]);
            if (onFile == 0) continue;
            if (onFile > 1) {
                mg += DoubledMg * (onFile - 1);
                eg += DoubledEg * (onFile - 1);
            }
            if ((pawns & AdjacentFilesMask[file]) == 0) {
                mg += IsolatedMg * onFile;
                eg += IsolatedEg * onFile;
            }
        }

        ulong bits = pawns;
        while (bits != 0) {
            int square = BitOperations.TrailingZeroCount(bits);
            bits &= bits - 1;
            if ((enemyPawns & PassedMask[isWhite ? 0 : 1, square]) != 0) continue;
            int rank = isWhite ? square / 8 : 7 - square / 8;
            mg += PassedMg[rank];
            eg += PassedEg[rank];
        }

        return (mg, eg);
    }

    // Without pawns, rooks or queens a side needs two minor pieces, and two knights alone can't force mate either
    private static bool CanForceMate(Board board, bool isWhite) {
        Bitboard pieces = board.Color[isWhite];
        if (!(pieces & (board.Type[Piece.Pawn] | board.Type[Piece.Rook] | board.Type[Piece.Queen])).IsEmpty) return true;

        int knights = (pieces & board.Type[Piece.Knight]).Count();
        int bishops = (pieces & board.Type[Piece.Bishop]).Count();
        return bishops >= 2 || (bishops >= 1 && knights >= 1);
    }

    private static int CalculateMaterial(Board board, bool isWhite, bool pawns = true) {
        int eval = 0;

        if (pawns) eval += (board.Type[Piece.Pawn] & board.Color[isWhite]).Count() * Pawn;
        eval += (board.Type[Piece.Knight] & board.Color[isWhite]).Count() * Knight;
        eval += (board.Type[Piece.Bishop] & board.Color[isWhite]).Count() * Bishop;
        eval += (board.Type[Piece.Rook] & board.Color[isWhite]).Count() * Rook;
        eval += (board.Type[Piece.Queen] & board.Color[isWhite]).Count() * Queen;

        return eval;
    }

    // The endgame weight grows as the losing side's pieces (not pawns) come off the board
    private static int MopUp(Board board, bool isWhite, int friendlyMaterial, int enemyMaterial, int enemyPieces) {
        float endgameWeight = 1 - Math.Min(1, enemyPieces / EndgameMaterialStart);
        if (friendlyMaterial <= enemyMaterial + Pawn * 2 || endgameWeight <= 0) return 0;

        int friendlyKingIndex = (board.Type[Piece.King] & board.Color[isWhite]).FirstBit;
        int enemyKingIndex = (board.Type[Piece.King] & board.Color[!isWhite]).FirstBit;

        int friendlyKingColumn = BoardHelper.ColumnIndex(friendlyKingIndex);
        int friendlyKingRow = BoardHelper.RowIndex(friendlyKingIndex);
        int enemyKingColumn = BoardHelper.ColumnIndex(enemyKingIndex);
        int enemyKingRow = BoardHelper.RowIndex(enemyKingIndex);

        // The further the enemy king from the center, and the closer the kings, the better
        int eval = Math.Max(3 - enemyKingColumn, enemyKingColumn - 4) * 50;
        eval += Math.Max(3 - enemyKingRow, enemyKingRow - 4) * 50;
        eval += (14 - (Math.Abs(friendlyKingColumn - enemyKingColumn) + Math.Abs(friendlyKingRow - enemyKingRow))) * 100;

        return (int) (eval * endgameWeight);
    }

    // PeSTO's piece values and piece-square tables (Ronald Friederich), as published on the Chess Programming Wiki
    private static readonly int[] MgValue = { 0, 82, 337, 365, 477, 1025, 0 };
    private static readonly int[] EgValue = { 0, 94, 281, 297, 512, 936, 0 };

    private static readonly int[][] MgTable = {
        new int[64],
        new[] { // Pawn
              0,   0,   0,   0,   0,   0,  0,   0,
             98, 134,  61,  95,  68, 126, 34, -11,
             -6,   7,  26,  31,  65,  56, 25, -20,
            -14,  13,   6,  21,  23,  12, 17, -23,
            -27,  -2,  -5,  12,  17,   6, 10, -25,
            -26,  -4,  -4, -10,   3,   3, 33, -12,
            -35,  -1, -20, -23, -15,  24, 38, -22,
              0,   0,   0,   0,   0,   0,  0,   0,
        },
        new[] { // Knight
            -167, -89, -34, -49,  61, -97, -15, -107,
             -73, -41,  72,  36,  23,  62,   7,  -17,
             -47,  60,  37,  65,  84, 129,  73,   44,
              -9,  17,  19,  53,  37,  69,  18,   22,
             -13,   4,  16,  13,  28,  19,  21,   -8,
             -23,  -9,  12,  10,  19,  17,  25,  -16,
             -29, -53, -12,  -3,  -1,  18, -14,  -19,
            -105, -21, -58, -33, -17, -28, -19,  -23,
        },
        new[] { // Bishop
            -29,   4, -82, -37, -25, -42,   7,  -8,
            -26,  16, -18, -13,  30,  59,  18, -47,
            -16,  37,  43,  40,  35,  50,  37,  -2,
             -4,   5,  19,  50,  37,  37,   7,  -2,
             -6,  13,  13,  26,  34,  12,  10,   4,
              0,  15,  15,  15,  14,  27,  18,  10,
              4,  15,  16,   0,   7,  21,  33,   1,
            -33,  -3, -14, -21, -13, -12, -39, -21,
        },
        new[] { // Rook
             32,  42,  32,  51, 63,  9,  31,  43,
             27,  32,  58,  62, 80, 67,  26,  44,
             -5,  19,  26,  36, 17, 45,  61,  16,
            -24, -11,   7,  26, 24, 35,  -8, -20,
            -36, -26, -12,  -1,  9, -7,   6, -23,
            -45, -25, -16, -17,  3,  0,  -5, -33,
            -44, -16, -20,  -9, -1, 11,  -6, -71,
            -19, -13,   1,  17, 16,  7, -37, -26,
        },
        new[] { // Queen
            -28,   0,  29,  12,  59,  44,  43,  45,
            -24, -39,  -5,   1, -16,  57,  28,  54,
            -13, -17,   7,   8,  29,  56,  47,  57,
            -27, -27, -16, -16,  -1,  17,  -2,   1,
             -9, -26,  -9, -10,  -2,  -4,   3,  -3,
            -14,   2, -11,  -2,  -5,   2,  14,   5,
            -35,  -8,  11,   2,   8,  15,  -3,   1,
             -1, -18,  -9,  10, -15, -25, -31, -50,
        },
        new[] { // King
            -65,  23,  16, -15, -56, -34,   2,  13,
             29,  -1, -20,  -7,  -8,  -4, -38, -29,
             -9,  24,   2, -16, -20,   6,  22, -22,
            -17, -20, -12, -27, -30, -25, -14, -36,
            -49,  -1, -27, -39, -46, -44, -33, -51,
            -14, -14, -22, -46, -44, -30, -15, -27,
              1,   7,  -8, -64, -43, -16,   9,   8,
            -15,  36,  12, -54,   8, -28,  24,  14,
        },
    };

    private static readonly int[][] EgTable = {
        new int[64],
        new[] { // Pawn
              0,   0,   0,   0,   0,   0,   0,   0,
            178, 173, 158, 134, 147, 132, 165, 187,
             94, 100,  85,  67,  56,  53,  82,  84,
             32,  24,  13,   5,  -2,   4,  17,  17,
             13,   9,  -3,  -7,  -7,  -8,   3,  -1,
              4,   7,  -6,   1,   0,  -5,  -1,  -8,
             13,   8,   8,  10,  13,   0,   2,  -7,
              0,   0,   0,   0,   0,   0,   0,   0,
        },
        new[] { // Knight
            -58, -38, -13, -28, -31, -27, -63, -99,
            -25,  -8, -25,  -2,  -9, -25, -24, -52,
            -24, -20,  10,   9,  -1,  -9, -19, -41,
            -17,   3,  22,  22,  22,  11,   8, -18,
            -18,  -6,  16,  25,  16,  17,   4, -18,
            -23,  -3,  -1,  15,  10,  -3, -20, -22,
            -42, -20, -10,  -5,  -2, -20, -23, -44,
            -29, -51, -23, -15, -22, -18, -50, -64,
        },
        new[] { // Bishop
            -14, -21, -11,  -8, -7,  -9, -17, -24,
             -8,  -4,   7, -12, -3, -13,  -4, -14,
              2,  -8,   0,  -1, -2,   6,   0,   4,
             -3,   9,  12,   9, 14,  10,   3,   2,
             -6,   3,  13,  19,  7,  10,  -3,  -9,
            -12,  -3,   8,  10, 13,   3,  -7, -15,
            -14, -18,  -7,  -1,  4,  -9, -15, -27,
            -23,  -9, -23,  -5, -9, -16,  -5, -17,
        },
        new[] { // Rook
            13, 10, 18, 15, 12,  12,   8,   5,
            11, 13, 13, 11, -3,   3,   8,   3,
             7,  7,  7,  5,  4,  -3,  -5,  -3,
             4,  3, 13,  1,  2,   1,  -1,   2,
             3,  5,  8,  4, -5,  -6,  -8, -11,
            -4,  0, -5, -1, -7, -12,  -8, -16,
            -6, -6,  0,  2, -9,  -9, -11,  -3,
            -9,  2,  3, -1, -5, -13,   4, -20,
        },
        new[] { // Queen
             -9,  22,  22,  27,  27,  19,  10,  20,
            -17,  20,  32,  41,  58,  25,  30,   0,
            -20,   6,   9,  49,  47,  35,  19,   9,
              3,  22,  24,  45,  57,  40,  57,  36,
            -18,  28,  19,  47,  31,  34,  39,  23,
            -16, -27,  15,   6,   9,  17,  10,   5,
            -22, -23, -30, -16, -16, -23, -36, -32,
            -33, -28, -22, -43,  -5, -32, -20, -41,
        },
        new[] { // King
            -74, -35, -18, -18, -11,  15,   4, -17,
            -12,  17,  14,  17,  17,  38,  23,  11,
             10,  17,  23,  15,  20,  45,  44,  13,
             -8,  22,  24,  27,  26,  33,  26,   3,
            -18,  -4,  21,  24,  27,  23,   9, -11,
            -19,  -3,  11,  21,  23,  16,   7,  -9,
            -27, -11,   4,  13,  14,   4,  -5, -17,
            -53, -34, -21, -11, -28, -14, -24, -43,
        },
    };
}
