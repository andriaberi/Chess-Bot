namespace Chess.App.Players;

using Chess.API;
using Chess.Engine;

abstract class Player {
    public bool IsWhite;

    public bool IsHuman;
    public bool IsBot => !IsHuman;

    public string PlayerType => IsHuman ? "Human" : "Bot";

    public Player(bool isWhite, bool isHuman) {
        this.IsWhite = isWhite;
        this.IsHuman = isHuman;
    }

    public abstract Move Search(Board board, double timeRemaining, double increment, CancellationToken cancel);
}