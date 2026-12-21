# Chess-Bot

Chess-Bot is a C#-based chess engine capable of playing chess against a human or another engine. It features move
generation, evaluation, and an iterative deepening alpha-beta search with transposition tables and time management for
real-time play. It comes with a desktop app to play it in, and a UCI mode for chess GUIs and engine matches.

![alt text](<Resources/Media/Demo.png>)

# Table of Contents

- [Overview](#overview)
- [Features](#features)
- [Architecture](#architecture)
- [Releases](#releases)
- [Setup Instructions](#setup-instructions)
- [Playing the Game](#playing-the-game)
- [UCI and Comparing Versions](#uci-and-comparing-versions)
- [Modifying the Codebase](#modifying-the-codebase)
- [License](#license)

# Overview

Chess-Bot is a modular engine written in C#. It supports all chess rules, evaluates board states, and searches for optimal moves using iterative deepening with alpha-beta pruning and transposition tables.

It plays at about **2535 Elo**, measured over 200 games against strength-limited Stockfish, and searches 10+ plies
in 3 seconds per move. Move generation runs at about **40M nodes/sec** in perft, and full search at about 3M.
Hash-move ordering, null-move pruning and late move reductions together added **+115 Elo**, measured with the
version-match pipeline described in [UCI and Comparing Versions](#uci-and-comparing-versions).

**How the rating was measured.** `make elo TC=60+0.6 ELO=2300` played 200 games with [fastchess](https://github.com/Disservin/fastchess)
against Stockfish 17.1 held to 2300 Elo (`UCI_LimitStrength`, `UCI_Elo=2300`, one thread, 16 MB hash), at 60 seconds
plus 0.6 seconds a move, the time control Stockfish's ratings are calibrated at. Both sides played the same random
openings from `Resources/Openings/Match.epd`, once with each color. Chess-Bot scored 79.5% (154 wins, 36 losses,
10 draws), +235 ± 56 Elo over Stockfish: a rating of about 2535, somewhere between 2479 and 2591 at 95% confidence.
Stockfish's limited ratings are anchored to the CCRL 40/4 list, so the number is on that scale, not FIDE's.

# Features

**Engine**

* Fully legal move generation (castling, en passant, promotion), verified with perft tests
* Bitboard architecture for high performance
* Magic bitboards for sliding pieces (rooks, bishops, queens)
* Iterative deepening alpha-beta with quiescence search and check extensions
* Move ordering by the transposition table's hash move, MVV-LVA, killer moves and history
* Null-move pruning, reverse futility pruning, delta pruning and late move reductions
* Tapered evaluation with PeSTO piece-square tables, pawn structure and the bishop pair
* Transposition table kept across moves to reuse prior calculations
* Opening book for games from the standard start position
* Time management based on the clock, increment and game phase
* Three difficulty levels: Easy, Medium and Hard
* UCI mode, so chess GUIs and tournament runners can use it

**App**

* Play as White or Black against the bot, or watch it play itself
* Bot panel with its best move, evaluation, depth, nodes, speed and think time
* Evaluation bar, evaluation graph over the game, and move history in algebraic notation
* Hint and resign buttons, arrows and circles for annotations, and a promotion piece picker
* Clocks (3, 5 or 10 minutes, or off) with an optional increment of 1, 2 or 5 seconds a move, sounds, and a result card with the reason the game ended
* Save the game as PGN, copy the position as FEN, flip the board
* Draw rules: stalemate, threefold repetition, the 50-move rule and insufficient material

# Architecture

| Component            | Description                                                      |
| -------------------- | ---------------------------------------------------------------- |
| `Board`              | Manages game state using Zobrist hashing                         |
| `MoveGenerator`      | Generates legal and pseudo-legal moves using bitboards           |
| `MagicNumbers`       | Precomputed constants for fast sliding piece move calculation    |
| `Bot`                | Implements search algorithms, time management, and move decisions|
| `Evaluation`         | Scores positions: tapered piece-square tables and pawn structure |
| `TranspositionTable` | Caches positions for faster repeated state lookups               |
| `OpeningBook`        | Database of grandmaster openings to guide early-game decisions   |
| `Arbiter`            | Decides when a game is over and why (mate, draws, time)          |
| `Game`               | Runs a game in the app: players, clocks, menu actions, rendering |
| `Pgn`                | Writes games as PGN                                              |
| `Uci`                | Speaks the UCI protocol on standard input and output             |
| `UI`                 | Visualizes the board and user interface (specific to this app)   |


# Releases

Every change to `main` that passes the checks is released on its own, as
`major.minor.patch` bumped by the commits' prefixes: `feat!:` (or a `BREAKING CHANGE:` line)
bumps major, `feat:` minor, and anything else patch, while a push of only `docs:`, `chore:`,
`ci:`, `test:`, `refactor:`, `style:` or `build:` commits releases nothing. Each is a tag and a
[GitHub release](https://github.com/andriaberi/Chess-Bot/releases) with its changes listed and
self-contained builds for Linux, Windows and macOS (Intel and Apple silicon), so no .NET install is needed.
Unpack one and run `Chess-Bot` (`Chess-Bot.exe` on Windows) from inside its folder, so it finds `Resources`.

# Setup Instructions

1. **Make Sure .NET SDK is Installed**  
   - You need **.NET 8.0 or higher**  
   - Download it from: [https://dotnet.microsoft.com/download](https://dotnet.microsoft.com/download)  
   - After installing, verify the installation with:  
     ```bash
     dotnet --version
     ```

2. **Clone the Repository**  
   ```bash
   git clone https://github.com/andriaberi/Chess-Bot.git
   cd Chess-Bot
   ```

3. **Run the Bot**
   ```bash
   make run
   ```

4. **Optional: Run the Tests**
   ```bash
   make test
   ```

Run `make` on its own to see every command:

| Command | What it does |
|---|---|
| `make install` | Restore NuGet packages |
| `make build` | Build the app and tests (Release; `CONFIG=Debug` to change) |
| `make run` | Build and play the game |
| `make publish` | Package a self-contained build into `dist/` (`RID=linux-x64\|win-x64\|osx-x64\|osx-arm64`, or pick from a menu) |
| `make clean` | Remove build artifacts |
| `make test` | Run the tests |
| `make perft` | Run the perft tests and show nodes, time and speed per position and depth |
| `make check` | Build everything and test (what CI runs) |
| `make format` | Fix whitespace to match `.editorconfig` |
| `make match` | Play two versions of the bot against each other (`OLD=v1.0.0`, optional `NEW=`, `GAMES=`, `TC=`) |
| `make elo` | Rate the bot against Stockfish held to a set strength (optional `ELO=1800`, `GAMES=`, `TC=`; needs Stockfish) |

Without `make`, use `dotnet run -c Release` and `dotnet test -c Release`.

# Playing the Game

* After running the program, a window will open with the board set up—human plays as White by default.
* Drag and drop a piece, or click it and then click its square, to make your move.
* Right-drag between squares to draw an arrow, or right-click a square to circle it; a left click clears them.
* The bot will respond automatically, typically within a few seconds. Its best move, evaluation, depth, nodes, speed
  and think time show on the left, with a graph of the evaluation over the game below them.
* The bar beside the board shows who is better, and the move history on the right lists every move played.
* **Hint** shows the bot's best move for you as an arrow; **Resign** ends the game after a second click.
* The **Menu** starts a new game (Play White, Play Black, AI vs AI) and sets the bot's difficulty, the clock and its increment.
  It can also save the game as PGN, copy the position as FEN, and flip the board.
  * **Easy** searches shallowly and picks among nearly equal moves at random, **Medium** searches a little deeper,
    and **Hard** searches as deep as its think time allows.
  * The clock is 3, 5 or 10 minutes, or off, plus an increment of 0, 1, 2 or 5 seconds after each move; both apply from the next game.
* When the game ends, a card shows the result and why (checkmate, stalemate, repetition, 50-move rule,
  insufficient material, time or resignation).
* To verify the engine, run the unit tests: `make test`
  * Tests live in the `Tests` folder and cover move generation (perft), the board, game rules, and the bot.
  * Every push and pull request runs the full suite on GitHub Actions.

# UCI and Comparing Versions

Started with `--uci`, the bot runs without a window as a [UCI](https://backscattering.de/chess/uci/) engine,
so chess GUIs (Arena, Cute Chess, Banksia) and tournament runners can use it:

```sh
dotnet bin/Release/net8.0/Chess-Bot.dll --uci
```

It supports `uci`, `isready`, `setoption` (`Difficulty`, `OwnBook`), `ucinewgame`, `position`, `go`
(`wtime`/`btime`/`winc`/`binc`, `movetime`, `depth`, `infinite`), `stop` and `quit`, and reports
`info depth … score … nodes … nps … time … pv …` as it searches.

Versions are git tags, and the engine reports its version as `Chess-Bot 1.2.0`
(`1.2.0+3` three commits later). To see whether a change made the bot stronger, play it against an earlier version:

```sh
make match OLD=v1.0.0                      # your working tree against v1.0.0
make match OLD=v1.0.0 NEW=v1.1.0   # two releases
make match OLD=v1.0.0 GAMES=400 TC=5+0.05
```

This needs [fastchess](https://github.com/Disservin/fastchess) or
[cutechess-cli](https://github.com/cutechess/cutechess) on your `PATH`. Both sides play the same random openings
from `Resources/Openings/Match.epd`, once with each color. At the end, `make match` says in plain words whether
the new version is stronger, weaker or not clearly different yet, and by about how many Elo, e.g.
`New version is stronger by about 35 Elo (somewhere between 15 and 55)`. Games are saved to `.match/games.pgn`.

# Modifying the Codebase

* To change the bot’s behavior, navigate to the `Scripts/Bot` folder.
* To work on move generation logic, go to `Scripts/Framework/Engine/Move Generation`.
* To modify the user interface, access `Scripts/Framework/App/UI`.
* For theme and general settings, check out `Scripts/Utilities`.

# License

This project is licensed under the MIT License. See `LICENSE`.

