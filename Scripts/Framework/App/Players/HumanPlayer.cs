namespace Chess.App.Players;

using Chess.API;
using Chess.Engine;

class HumanPlayer : Player {
    public HumanPlayer(bool isWhite) : base(isWhite, true) { }

    public override Move Search(Board board, double timeRemaining, double increment, CancellationToken cancel) {
        return Move.NullMove;
    }
}