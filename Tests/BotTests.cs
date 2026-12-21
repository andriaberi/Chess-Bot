namespace Chess.Tests;

using Chess.API;
using Chess.Engine;
using static TestHelpers;

public class BotTests {
    // With 5 minutes on the clock the bot thinks for about a second per move
    private const double Clock = 300;

    [Fact]
    public void FindsMateInOne() {
        Board board = new Board("");
        Play(board, "f2f3", "e7e5", "g2g4");

        Move move = Chess.Bot.Bot.Think(board, Clock);

        Assert.Equal("d8h4", Uci(move));
    }

    [Fact]
    public void EasyLevel_StillFindsMateInOne() {
        Board board = new Board("");
        Play(board, "f2f3", "e7e5", "g2g4");

        Chess.Bot.Bot.Level = Chess.Bot.Difficulty.Easy;
        try {
            Assert.Equal("d8h4", Uci(Chess.Bot.Bot.Think(board, Clock)));
        } finally {
            Chess.Bot.Bot.Level = Chess.Bot.Difficulty.Hard;
        }
    }

    [Fact]
    public void ReportsMateDistance() {
        // Black mates in one: reported from white's point of view
        Board board = new Board("");
        Play(board, "f2f3", "e7e5", "g2g4");
        Chess.Bot.Bot.Think(board, Clock);
        Assert.Equal(-1, Chess.Bot.Bot.LastSearch!.MateIn);

        // Rook ladder: 1. Ra7 Kg8 2. Rb8#, with no mate in one
        board = new Board("7k/8/8/8/8/8/1R6/R3K3 w - - 0 1");
        Chess.Bot.Bot.Think(board, Clock);
        Assert.Equal(2, Chess.Bot.Bot.LastSearch!.MateIn);
    }

    [Fact]
    public void TranspositionTable_KeepsMateDistanceWhenReachedAtAnotherPly() {
        // Stored 3 plies from the root with a mate 4 plies further on (ply 7), then reached again at ply 1: mate is at ply 5
        Board board = new Board("");
        Chess.Bot.TranspositionTable.Clear();
        Chess.Bot.TranspositionTable.RecordHash(board, 5, -1000000 + 7, Chess.Bot.HashFlag.Exact, Move.NullMove, 3);

        Assert.Equal(-1000000 + 5, Chess.Bot.TranspositionTable.ProbeHash(board, 5, -2000000, 2000000, 1));
    }

    [Theory]
    [InlineData("4k3/8/7n/8/8/8/8/2B1K3 w - - 0 1")] // K+B vs K+N
    [InlineData("4k3/8/8/8/8/2B5/8/4K3 w - - 0 1")]  // K+B vs K
    [InlineData("4k3/8/8/8/8/2NN4/8/4K3 b - - 0 1")] // K+N+N vs K
    public void Evaluate_IsLevelWhenNeitherSideCanForceMate(string fen) {
        Assert.Equal(0, Chess.Bot.Evaluation.Evaluate(new Board(fen)));
    }

    // Each position and its mirror (ranks flipped, colors swapped) must score the same for the side to move
    [Theory]
    [InlineData("r1bqkbnr/pppp1ppp/2n5/4p3/4P3/5N2/PPPP1PPP/RNBQKB1R w KQkq - 2 3", "rnbqkb1r/pppp1ppp/5n2/4p3/4P3/2N5/PPPP1PPP/R1BQKBNR b KQkq - 2 3")]
    [InlineData("8/3k4/8/2P5/8/8/5K2/8 w - - 0 1", "8/5k2/8/8/2p5/8/3K4/8 b - - 0 1")]
    public void Evaluate_IsSymmetricBetweenColors(string fen, string mirrored) {
        int eval = Chess.Bot.Evaluation.Evaluate(new Board(fen));
        Assert.NotEqual(0, eval);
        Assert.Equal(eval, Chess.Bot.Evaluation.Evaluate(new Board(mirrored)));
    }

    [Fact]
    public void Evaluate_FavorsBishopAndKnightAgainstABareKing() {
        Assert.True(Chess.Bot.Evaluation.Evaluate(new Board("4k3/8/8/8/8/2BN4/8/4K3 w - - 0 1")) > 0);
    }

    [Fact]
    public void CapturesAHangingQueen() {
        Board board = new Board("");
        Play(board, "e2e4", "d7d5", "d1g4"); // The queen on g4 can be taken by the c8 bishop

        Move move = Chess.Bot.Bot.Think(board, Clock);

        Assert.Equal("c8g4", Uci(move));
    }

    [Fact]
    public void CancelledSearch_StopsEarlyAndLeavesTheBoardUnchanged() {
        Board board = new Board("");
        string before = Snapshot(board);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        Chess.Bot.Bot.Think(board, Clock, cancel.Token);

        Assert.True(stopwatch.Elapsed < TimeSpan.FromMilliseconds(500), $"Search ran for {stopwatch.Elapsed.TotalMilliseconds} ms after being cancelled");
        Assert.Equal(before, Snapshot(board));
    }

    [Fact]
    public void Search_LeavesTheBoardUnchanged() {
        Board board = new Board("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 20");
        string before = Snapshot(board);

        Move move = Chess.Bot.Bot.Think(board, Clock);

        Assert.Equal(before, Snapshot(board));
        Assert.Contains(MoveGenerator.GenerateMoves(board), legal => legal == move);
    }
}
