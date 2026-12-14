namespace Chess.ChessEngine;

using Chess.API;

class MoveUtility {
    // What MakeMove overwrites, so UnmakeMove can restore it; one entry per move made
    readonly record struct UndoState(Piece KilledPiece, int CastlingRights, int EnPassantSquare, int HalfMoveClock);
    static List<UndoState> history = new List<UndoState>();

    // Where the rook moves from and to when the king castles onto kingTarget
    public static (int Source, int Target) CastlingRookSquares(int kingTarget) {
        bool kingSide = kingTarget == 62 || kingTarget == 6;
        return kingSide ? (kingTarget + 1, kingTarget - 1) : (kingTarget - 2, kingTarget + 1);
    }

    // Castling rights left once the rook on this corner square moves or is captured
    static int RookCornerMask(int square) => square switch {
        0 => 0b1011,
        7 => 0b0111,
        56 => 0b1110,
        63 => 0b1101,
        _ => 0b1111
    };

    public static void MakeMove(Board board, Move move) {
        history.Add(new UndoState(board.Square[move.Target], board.CastlingRights, board.EnPassantSquare, board.HalfMoveClock));

        // Captures and pawn moves reset the 50-move counter
        if (!board.Square[move.Target].IsNone || board.Square[move.Source].Type == Piece.Pawn) {
            board.HalfMoveClock = 0;
        } else {
            board.HalfMoveClock++;
        }

        board.EnPassantSquare = -1;

        // Update bitboards
        Piece sourcePiece = board.Square[move.Source];
        Piece targetPiece = board.Square[move.Target];

        // IMPORTANT: Update enemy bitboard before updating friendly bitboard
        // This will cause the problem if the moved piece and the captured piece are the same
        if (targetPiece.Type != Piece.None) {
            // Update target piece bitboard
            board.Type[targetPiece.Type].ClearBit(move.Target);

            // Update enemy color bitboard
            board.Color[!board.IsWhiteTurn].ClearBit(move.Target);
        }

        // Update source piece bitboard
        board.Type[sourcePiece.Type].ClearBit(move.Source);
        board.Type[sourcePiece.Type].SetBit(move.Target);

        // Update friendly color bitboard
        board.Color[board.IsWhiteTurn].ClearBit(move.Source);
        board.Color[board.IsWhiteTurn].SetBit(move.Target);

        // Update square array
        board.Square[move.Target] = board.Square[move.Source];
        board.Square[move.Source] = new Piece(Piece.None);

        if (move.IsPromotion) {
            Piece promotingTo = new Piece(move.PromotingTo, board.IsWhiteTurn ? Piece.White : Piece.Black);
            board.Type[promotingTo.Type].SetBit(move.Target);
            board.Type[Piece.Pawn].ClearBit(move.Target);

            board.Square[move.Target] = promotingTo;
        }

        // Castling
        if (move.Flag == Move.Castling) {
            var (rookSource, rookTarget) = CastlingRookSquares(move.Target);

            // Update rook bitboard
            board.Type[Piece.Rook].ClearBit(rookSource);
            board.Type[Piece.Rook].SetBit(rookTarget);

            // Update friendly color bitboard
            board.Color[board.IsWhiteTurn].ClearBit(rookSource);
            board.Color[board.IsWhiteTurn].SetBit(rookTarget);

            // Update square array
            board.Square[rookTarget] = board.Square[rookSource];
            board.Square[rookSource] = new Piece(Piece.None);
        }

        // En passant
        if (move.Flag == Move.EnPassant) {
            int target = board.IsWhiteTurn ? move.Target - 8 : move.Target + 8;

            // Update target piece bitboard
            board.Type[Piece.Pawn].ClearBit(target);

            // Update enemy color bitboard
            board.Color[!board.IsWhiteTurn].ClearBit(target);

            // Update square array
            board.Square[target] = new Piece(Piece.None);
        }

        // Update en passant square
        if (sourcePiece.Type == Piece.Pawn && Math.Abs(move.Source - move.Target) == 16) {
            board.EnPassantSquare = board.IsWhiteTurn ? move.Source + 8 : move.Source - 8;
        }

        // If king moves, update castling rights
        if (sourcePiece.Type == Piece.King) {
            board.CastlingRights &= board.IsWhiteTurn ? 0b0011 : 0b1100;
        }

        // If a rook moves from or is captured on its corner, that side can't castle there any more
        if (sourcePiece.Type == Piece.Rook) board.CastlingRights &= RookCornerMask(move.Source);
        if (targetPiece.Type == Piece.Rook) board.CastlingRights &= RookCornerMask(move.Target);
    }

    public static void UnmakeMove(Board board, Move move) {
        // Restore source piece bitboard
        board.Type[board.Square[move.Target].Type].ClearBit(move.Target);
        board.Type[board.Square[move.Target].Type].SetBit(move.Source);

        // Restore friendly color bitboard
        board.Color[board.IsWhiteTurn].ClearBit(move.Target);
        board.Color[board.IsWhiteTurn].SetBit(move.Source);

        // Undo en passant
        if (move.Flag == Move.EnPassant) {
            int target = board.IsWhiteTurn ? move.Target - 8 : move.Target + 8;

            // Restore target piece bitboard
            board.Type[Piece.Pawn].SetBit(target);

            // Restore enemy color bitboard
            board.Color[!board.IsWhiteTurn].SetBit(target);

            // Restore square array
            board.Square[target] = new Piece(board.IsWhiteTurn ? Piece.Black : Piece.White, Piece.Pawn);
        }

        // Undo castling
        if (move.Flag == Move.Castling) {
            var (rookSource, rookTarget) = CastlingRookSquares(move.Target);

            // Restore rook bitboard
            board.Type[Piece.Rook].SetBit(rookSource);
            board.Type[Piece.Rook].ClearBit(rookTarget);

            // Restore friendly color bitboard
            board.Color[board.IsWhiteTurn].SetBit(rookSource);
            board.Color[board.IsWhiteTurn].ClearBit(rookTarget);

            // Restore square array
            board.Square[rookSource] = board.Square[rookTarget];
            board.Square[rookTarget] = new Piece(Piece.None);
        }

        // Undo promotion
        if (move.IsPromotion) {
            // Restore bitboards
            board.Type[move.PromotingTo].ClearBit(move.Source);
            board.Type[Piece.Pawn].SetBit(move.Source);

            // Restore square array
            board.Square[move.Target] = new Piece(Piece.Pawn, board.IsWhiteTurn ? Piece.White : Piece.Black);
        }

        UndoState undo = history[^1];
        history.RemoveAt(history.Count - 1);

        // Restore target piece bitboard if it was captured
        if (undo.KilledPiece.Type != Piece.None) {
            board.Type[undo.KilledPiece.Type].SetBit(move.Target);
            board.Color[!board.IsWhiteTurn].SetBit(move.Target);
        }

        // Restore square array
        board.Square[move.Source] = board.Square[move.Target];
        board.Square[move.Target] = undo.KilledPiece;

        // Restore castling rights and en passant square
        board.CastlingRights = undo.CastlingRights;
        board.EnPassantSquare = undo.EnPassantSquare;

        // Update halfmove clock
        board.HalfMoveClock = undo.HalfMoveClock;
    }
}