namespace Chess.App.Players;

using Chess.API;
using Chess.Bot;
using Chess.Engine;

class BotPlayer : Player {
    public BotPlayer(bool isWhite) : base(isWhite, false) { }

    public override Move Search(Board board, double timeRemaining, double increment, CancellationToken cancel) {
        return Bot.Think(board, timeRemaining, cancel, increment: increment);
    }
}