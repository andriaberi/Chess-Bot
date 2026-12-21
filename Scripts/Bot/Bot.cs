namespace Chess.Bot;

using Chess.API;
using Chess.Engine;

// Easy searches shallowly and picks among nearly equal moves at random, Medium searches a little deeper,
// Hard searches as deep as its think time allows
enum Difficulty { Easy, Medium, Hard }

class Bot {
    public static Difficulty Level = Difficulty.Hard;

    // Deepest search, longest think per move in seconds, and random noise added to move scores in centipawns
    static (int MaxDepth, double MaxThinkTime, int Noise) LevelSettings(Difficulty level) => level switch {
        Difficulty.Easy => (2, 0.5, 150),
        Difficulty.Medium => (4, 1.0, 0),
        _ => (int.MaxValue, double.MaxValue, 0)
    };

    const int PositiveInfinity = 1000000000;
    const int NegativeInfinity = -1000000000;
    const int Checkmate = -1000000;
    const int MaxMatePly = 1000; // Scores within this many plies of checkmate are mate scores

    // Piece values used for move ordering and delta pruning (not evaluation), indexed by piece type
    static readonly int[] pieceValue = {
        0, Evaluation.Pawn, Evaluation.Knight, Evaluation.Bishop, Evaluation.Rook, Evaluation.Queen, PositiveInfinity
    };

    static double timeLimitSeconds;
    static CancellationToken searchToken;
    static bool SearchCancelled => searchToken.IsCancellationRequested;
    static long nodes;

    // Stats of the latest search, replaced after every completed iteration so the UI can show them live
    public static volatile SearchInfo? LastSearch;

    // Called after every completed iteration, on the searching thread; the UCI mode reports each one as an info line
    public static Action<SearchInfo>? IterationCompleted;

    // Quiet moves that caused a beta cutoff: two per ply (killers), and a score per side, source and target (history)
    const int MaxPly = 256;
    static readonly Move[,] killers = new Move[MaxPly, 2];
    static readonly int[,,] history = new int[2, 64, 64];

    public static Move CurrentBestMove = Move.NullMove;
    public static Move OverallBestMove = Move.NullMove;

    // Entry point: searches for best move within a time budget, or until the caller cancels it
    // Plays at the chosen Level unless another is given, as for a hint
    // A UCI controller can also give the clock's increment, fix the think time (go movetime; infinity for go infinite)
    // or cap the depth (go depth)
    public static Move Think(Board board, double timeLeft, CancellationToken cancel = default, Difficulty? level = null,
                             double increment = 0, double? thinkTime = null, int? depthLimit = null) {
        OverallBestMove = Move.NullMove;
        nodes = 0;
        var (maxDepth, maxThinkTime, noise) = LevelSettings(level ?? Level);

        // Most of each increment can be spent, as it comes back after the move, but never more than half the clock
        double clockTime = Math.Min(GetThinkTime(board, timeLeft) + increment * 0.75, Math.Max(timeLeft / 2, 0.01));
        timeLimitSeconds = thinkTime ?? Math.Min(clockTime, maxThinkTime);
        if (depthLimit != null) maxDepth = Math.Min(maxDepth, depthLimit.Value);

        // Each search gets its own timer, so a timer left over from an earlier search cannot cut this one short
        using var searchTimer = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        if (!double.IsPositiveInfinity(timeLimitSeconds)) searchTimer.CancelAfter(TimeSpan.FromSeconds(timeLimitSeconds));
        searchToken = searchTimer.Token;

        int depthSearched = 0, eval = 0;
        // The transposition table is kept between moves, since its entries stay valid; a new game clears it
        Array.Clear(killers);
        Array.Clear(history);

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        SearchInfo info = new SearchInfo(Move.NullMove, 0, 0, 0, 0, 0, timeLimitSeconds, DateTime.Now, Thinking: true);
        LastSearch = info;

        for (int depth = 1; depth <= maxDepth; depth++) {
            if (SearchCancelled) break;

            CurrentBestMove = Move.NullMove;
            depthSearched = depth;
            eval = Search(board, depth);

            if (!CurrentBestMove.IsNull) {
                OverallBestMove = CurrentBestMove;
            }

            // A cancelled iteration returns a meaningless score, so only completed ones are reported
            if (!SearchCancelled) {
                int whiteEval = board.IsWhiteTurn ? eval : -eval;
                info = info with {
                    Move = OverallBestMove, Eval = whiteEval, MateIn = MateIn(whiteEval), Depth = depth, Nodes = nodes,
                    Seconds = stopwatch.Elapsed.TotalSeconds, Line = PrincipalVariation(board, OverallBestMove, depth)
                };
                LastSearch = info;
                IterationCompleted?.Invoke(info);
            }
        }

        if (noise > 0 && !SearchCancelled) OverallBestMove = NoisyBestMove(board, depthSearched, noise);

        // The move played can come from a depth cut short by the clock, or from the noise of a weaker level,
        // so the line last reported is brought in line with it; its score is still the last completed depth's
        if (!OverallBestMove.IsNull && OverallBestMove != info.Move) {
            info = info with { Move = OverallBestMove, Line = PrincipalVariation(board, OverallBestMove, Math.Max(1, info.Depth)) };
            IterationCompleted?.Invoke(info);
        }

        LastSearch = info with { Move = OverallBestMove, Nodes = nodes, Seconds = stopwatch.Elapsed.TotalSeconds, Thinking = false };
        return OverallBestMove;
    }

    // The line the search expects: the best move, then the best reply stored in the transposition table for each position after it
    // Stops at a move that isn't legal (the entry may belong to another position), at a position the line already passed,
    // and where the game would be drawn (fifty-move rule, threefold repetition), since nothing can be played after that
    static List<Move> PrincipalVariation(Board board, Move first, int maxLength) {
        var line = new List<Move>();
        var seen = new HashSet<ulong>();

        Move move = first;
        while (!move.IsNull && line.Count < maxLength && seen.Add(board.ZobristKey)) {
            if (line.Count > 0 && (board.HalfMoveClock >= 100 || board.CountZobristKeys(board.ZobristKey) >= 3)) break;
            if (!MoveGenerator.GenerateMoves(board).Contains(move)) break;

            board.MakeMove(move);
            line.Add(move);
            move = TranspositionTable.TryProbe(board.ZobristKey, out HashEntry entry) ? entry.Move : Move.NullMove;
        }

        for (int i = line.Count - 1; i >= 0; i--) board.UnmakeMove(line[i]);
        return line;
    }

    // Scores every move with random noise added, so weaker levels sometimes play a slightly worse move
    // Mates and clear material swings still outweigh the noise
    static Move NoisyBestMove(Board board, int depth, int noise) {
        Move best = Move.NullMove;
        int bestScore = NegativeInfinity;

        foreach (Move move in MoveGenerator.GenerateMoves(board)) {
            board.MakeMove(move);
            int score = -Search(board, depth - 1, NegativeInfinity, PositiveInfinity, 1) + Random.Shared.Next(-noise, noise + 1);
            board.UnmakeMove(move);

            if (SearchCancelled) return OverallBestMove;
            if (score > bestScore) {
                bestScore = score;
                best = move;
            }
        }

        return best.IsNull ? OverallBestMove : best;
    }

    // Main minimax search with alpha-beta pruning; ply is the distance from the root
    // allowNull is false right after a null move, so two passes in a row can't cancel out
    public static int Search(Board board, int depth, int alpha = NegativeInfinity, int beta = PositiveInfinity, int ply = 0,
                             bool allowNull = true) {
        bool firstCall = ply == 0;
        if (SearchCancelled) return 0;
        nodes++;

        // A repeat inside the search is scored as a draw: whatever forced it once can force it again
        if (!firstCall && board.CountZobristKeys(board.ZobristKey) >= 2) return 0;

        int hashF = HashFlag.Alpha;
        bool inCheck = MoveHelper.IsInCheck(board, board.IsWhiteTurn);
        bool pvNode = beta - alpha > 1;

        // Check extension: a check is searched a ply deeper, so forcing lines aren't cut off at the horizon
        if (inCheck && ply < MaxPly / 2) depth++;

        // Probe transposition table for prior result
        int? val = TranspositionTable.ProbeHash(board, depth, alpha, beta, ply);
        if (val.HasValue) {
            if (firstCall) {
                Move move = TranspositionTable.GetEntry(board.ZobristKey).Move;
                if (!move.IsNull) CurrentBestMove = move;
            }
            return val.Value;
        }

        if (depth == 0) return QuiescenceSearch(board, alpha, beta);

        // Reverse futility pruning: near the horizon, a position so far above beta that a margin per ply can't
        // bring it back down is cut off without searching
        if (!pvNode && !inCheck && depth <= 6 && !IsMateScore(beta)) {
            int staticEval = Evaluation.Evaluate(board);
            if (staticEval - 80 * depth >= beta) return beta;
        }

        // Null-move pruning: if passing the turn to a shallower search still holds beta, a real move almost surely would too
        // Not in check (passing would be illegal), and not without pieces, where passing can beat every move (zugzwang)
        if (allowNull && !firstCall && !inCheck && depth >= 3 && !IsMateScore(beta) && HasPieces(board)) {
            int reduction = depth > 6 ? 3 : 2;
            int enPassantSquare = board.MakeNullMove();
            int nullEval = -Search(board, Math.Max(depth - 1 - reduction, 0), -beta, -beta + 1, ply + 1, allowNull: false);
            board.UnmakeNullMove(enPassantSquare);

            if (SearchCancelled) return 0;
            if (nullEval >= beta) return beta;
        }

        // The best move stored for this position, from a shallower search, is tried first
        Move hashMove = TranspositionTable.TryProbe(board.ZobristKey, out HashEntry entry) ? entry.Move : Move.NullMove;

        List<Move> moves = MoveGenerator.GenerateMoves(board);
        Order(moves, board, hashMove, ply);

        if (moves.Count == 0) {
            if (inCheck) {
                return Checkmate + ply; // Mate found, a quicker mate scores further from zero
            }
            return 0; // Stalemate
        }

        Move bestMoveThisPosition = Move.NullMove;

        bool canReduce = depth >= 3 && !inCheck;

        for (int i = 0; i < moves.Count; i++) {
            Move move = moves[i];
            bool quiet = board.Square[move.Target].Type == Piece.None && !move.IsEnPassant && !move.IsPromotion;

            board.MakeMove(move);
            int eval;
            if (i == 0) {
                eval = -Search(board, depth - 1, -beta, -alpha, ply + 1);
            } else {
                // Moves after the first are expected to be worse, so they are only checked against alpha (null window),
                // and late quiet ones a level shallower (late move reductions)
                // A move that beats alpha anyway is searched again at full depth, then with the full window
                int reduction = canReduce && i >= 3 && quiet && !MoveHelper.IsInCheck(board, board.IsWhiteTurn) ? 1 : 0;
                eval = -Search(board, depth - 1 - reduction, -alpha - 1, -alpha, ply + 1);
                if (eval > alpha && reduction > 0) eval = -Search(board, depth - 1, -alpha - 1, -alpha, ply + 1);
                if (eval > alpha && eval < beta) eval = -Search(board, depth - 1, -beta, -alpha, ply + 1);
            }
            board.UnmakeMove(move);

            if (SearchCancelled) return 0;

            if (eval >= beta) {
                if (quiet && ply < MaxPly) {
                    if (killers[ply, 0] != move) {
                        killers[ply, 1] = killers[ply, 0];
                        killers[ply, 0] = move;
                    }
                    int side = board.IsWhiteTurn ? 0 : 1;
                    history[side, move.Source, move.Target] = Math.Min(history[side, move.Source, move.Target] + depth * depth, 1 << 20);
                }
                TranspositionTable.RecordHash(board, depth, beta, HashFlag.Beta, move, ply);
                return beta;
            }

            if (eval > alpha) {
                hashF = HashFlag.Exact;
                alpha = eval;
                bestMoveThisPosition = move;

                if (firstCall) CurrentBestMove = move;
            }
        }

        TranspositionTable.RecordHash(board, depth, alpha, hashF, bestMoveThisPosition, ply);
        return alpha;
    }

    // Whether the side to move has a knight, bishop, rook or queen
    static bool HasPieces(Board board) {
        Bitboard pieces = board.Type[Piece.Knight] | board.Type[Piece.Bishop] | board.Type[Piece.Rook] | board.Type[Piece.Queen];
        return !(pieces & board.Color[board.IsWhiteTurn]).IsEmpty;
    }

    public static bool IsMateScore(int eval) => Math.Abs(eval) > -Checkmate - MaxMatePly;

    // Mate scores are checkmate + the ply of the mate, counted from the root.
    // Returns moves until mate, signed like the eval, or 0 when no mate was found
    static int MateIn(int eval) {
        if (!IsMateScore(eval)) return 0;

        int matePly = -Checkmate - Math.Abs(eval);
        int movesToMate = (matePly + 1) / 2;
        return eval > 0 ? movesToMate : -movesToMate;
    }

    // Quiescence search to avoid horizon effect on captures
    public static int QuiescenceSearch(Board board, int alpha, int beta) {
        if (SearchCancelled) return 0;
        nodes++;

        // No repetition check: every move here is a capture, so no position can come back
        int standPat = Evaluation.Evaluate(board);
        if (standPat >= beta) return beta;
        alpha = Math.Max(alpha, standPat);

        List<Move> moves = MoveGenerator.GenerateCaptureMoves(board);
        Order(moves, board);

        foreach (Move move in moves) {
            // Delta pruning: a capture that can't lift the score to alpha even with a margin isn't worth searching
            int captured = move.IsEnPassant ? Piece.Pawn : board.Square[move.Target].Type;
            if (!move.IsPromotion && standPat + pieceValue[captured] + 200 <= alpha) continue;

            board.MakeMove(move);
            int eval = -QuiescenceSearch(board, -beta, -alpha);
            board.UnmakeMove(move);

            if (SearchCancelled) return 0;
            if (eval >= beta) return beta;

            alpha = Math.Max(alpha, eval);
        }

        return alpha;
    }

    // Orders moves to improve alpha-beta efficiency
    // ply is -1 in quiescence search, which has no quiet moves to rank by killers and history
    public static void Order(List<Move> moves, Board board, Move hashMove = default, int ply = -1) {
        // Squares attacked by the opponent are the same for every move, so compute them once
        // Skipped in quiescence search, where captures are ordered well enough by MVV-LVA alone
        Bitboard unsafeSquares = ply >= 0 ? MoveHelper.GetUnsafeSquares(board, board.IsWhiteTurn) : Bitboard.Null;

        Span<Move> sorted = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(moves);
        Span<int> scores = stackalloc int[sorted.Length];
        for (int i = 0; i < sorted.Length; i++)
            scores[i] = -(!hashMove.IsNull && sorted[i] == hashMove ? PositiveInfinity : Score(sorted[i], board, unsafeSquares, ply));

        scores.Sort(sorted); // Ascending on negated scores = best move first
    }

    // Heuristic move scoring for ordering
    public static int Score(Move move, Board board, Bitboard unsafeSquares, int ply = -1) {
        if (move == OverallBestMove) return PositiveInfinity; // Prioritize best move found in previous iterations

        int score = 0;

        int movedPiece = board.Square[move.Source].Type;
        int capturedPiece = board.Square[move.Target].Type;

        // MVV-LVA: prioritize high-value captures with low-value attackers
        if (capturedPiece != Piece.None)
            score += 10 * pieceValue[capturedPiece] - pieceValue[movedPiece];

        // Promote earlier
        if (move.IsPromotion)
            score += pieceValue[move.PromotingTo];

        // Quiet moves: killers just below even captures, the rest by history (capped below the killer bonus)
        if (capturedPiece == Piece.None && !move.IsPromotion && ply >= 0 && ply < MaxPly) {
            if (move == killers[ply, 0]) score += 8000;
            else if (move == killers[ply, 1]) score += 7000;
            else score += Math.Min(history[board.IsWhiteTurn ? 0 : 1, move.Source, move.Target] / 16, 6000);
        }

        // Discourage moving into danger
        if (unsafeSquares.Contains(move.Target))
            score -= pieceValue[movedPiece];

        return score;
    }

    // Dynamic time allocation based on game phase and time left
    public static double GetThinkTime(Board board, double timeLeft) {
        const double MinTime = 0.05;
        const double MaxTime = 3.0;

        int pieceCount = 0;
        foreach (var square in board.Square) {
            if (square.Type != Piece.None) pieceCount++;
        }

        int estimatedMovesRemaining = 30;
        if (pieceCount < 12) estimatedMovesRemaining = 20;
        else if (pieceCount > 24) estimatedMovesRemaining = 40;

        double flexibilityMultiplier = 1.0;
        if (timeLeft > 60) flexibilityMultiplier = 1.5;
        else if (timeLeft < 10) flexibilityMultiplier = 0.5;

        double thinkTime = timeLeft / estimatedMovesRemaining * flexibilityMultiplier;

        // Divide by 10 to preserve a buffer for future moves
        return Math.Clamp(thinkTime / 10, MinTime, MaxTime);
    }
}

// Eval is in centipawns and MateIn in moves, both from white's point of view. MateIn is 0 when no mate was found
record SearchInfo(Move Move, int Eval, int MateIn, int Depth, long Nodes, double Seconds, double TimeLimit, DateTime StartedAt, bool Thinking = false, bool FromBook = false, List<Move>? Line = null);
