namespace Chess.ChessEngine;

using Chess.API;

class MoveHelper {
    // The magic lookups mask the occupancy themselves, so the whole board can be passed in
    public static Bitboard StraightMoves(Board board, int index) {
        return Magic.GetRookAttacks(index, board.Occupied);
    }

    public static Bitboard DiagonalMoves(Board board, int index) {
        return Magic.GetBishopAttacks(index, board.Occupied);
    }

    // Key idea: Get all the squares that are attacked by the enemy pieces
    // Can be done by generating all the moves for the enemy pieces and combining them
    // Pseudo-legal moves need to be calculated only, as the king can't move to a square that is attacked by the enemy, even if the enemy piece is pinned
    public static Bitboard GetUnsafeSquares(Board board, bool color) {
        Bitboard result = Bitboard.Null;

        // Enemy pawns
        Bitboard pawns = board.Type[Piece.Pawn] & board.Color[!color];
        if (color) {
            result |= (pawns >> 7) & ~Masks.Column[0];
            result |= (pawns >> 9) & ~Masks.Column[7];
        } else {
            result |= (pawns << 7) & ~Masks.Column[7];
            result |= (pawns << 9) & ~Masks.Column[0];
        }

        // Enemy knights
        Bitboard knights = board.Type[Piece.Knight] & board.Color[!color];
        while (!knights.IsEmpty) {
            int index = knights.FirstBit;

            result |= Masks.KnightAttacks[index];

            knights.ClearBit(index);
        }

        // Enemy sliding pieces
        Bitboard straight = (board.Type[Piece.Rook] | board.Type[Piece.Queen]) & board.Color[!color];
        while (!straight.IsEmpty) {
            int index = straight.FirstBit;

            result |= StraightMoves(board, index);

            straight.ClearBit(index);
        }

        Bitboard diagonal = (board.Type[Piece.Bishop] | board.Type[Piece.Queen]) & board.Color[!color];
        while (!diagonal.IsEmpty) {
            int index = diagonal.FirstBit;

            result |= DiagonalMoves(board, index);

            diagonal.ClearBit(index);
        }

        // Enemy king
        int kingIndex = (board.Type[Piece.King] & board.Color[!color]).FirstBit;
        result |= Masks.KingAttacks[kingIndex];

        return result;
    }

    public static bool IsInCheck(Board board, bool color) {
        return !(GetUnsafeSquares(board, color) & board.Type[Piece.King] & board.Color[color]).IsEmpty;
    }

    public static Bitboard GetEnPassant(Board board) {
        if (board.EnPassantSquare == -1) return new Bitboard(0);
        return BitboardHelper.GetBitAt(board.EnPassantSquare);
    }

    // Extract all moves for pawns
    // All pawns moves are generated all together, so considering pins and en passant is tricky
    public static void ExtractPawnMoves(List<Move> moves, Bitboard bitboard, int dir, bool promotion = false, bool enPassant = false, Bitboard[]? pins = null, Bitboard pinnedPieces = default, Board? board = null) {
        while (!bitboard.IsEmpty) {
            int index = bitboard.FirstBit;
            int source = index - dir;
            bitboard.ClearBit(index);

            // A pinned pawn may only move along its pin
            if (pins != null && pinnedPieces.Contains(source) && !pins[source].Contains(index)) continue;

            if (promotion) {
                moves.Add(new Move(source, index, Move.QueenPromotion));
                moves.Add(new Move(source, index, Move.BishopPromotion));
                moves.Add(new Move(source, index, Move.KnightPromotion));
                moves.Add(new Move(source, index, Move.RookPromotion));
            } else if (enPassant && board != null) {
                Move move = new Move(source, index, Move.EnPassant);

                board.MakeMove(move);
                if (!IsInCheck(board, !board.IsWhiteTurn)) {
                    moves.Add(move);
                }
                board.UnmakeMove(move);
            } else {
                moves.Add(new Move(source, index));
            }
        }
    }

    // Extract all moves for any other piece
    // All other pieces moves are generated one by one, so considering pins are not necessary
    public static void ExtractMoves(List<Move> moves, Bitboard bitboard, int index) {
        while (!bitboard.IsEmpty) {
            int target = bitboard.FirstBit;
            moves.Add(new Move(index, target));
            bitboard.ClearBit(target);
        }
    }
}