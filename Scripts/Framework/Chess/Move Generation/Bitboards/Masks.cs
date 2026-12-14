namespace Chess.ChessEngine;

class Masks {
    public static Bitboard[] Row = {
        new Bitboard(0x00000000000000ff),
        new Bitboard(0x000000000000ff00),
        new Bitboard(0x0000000000ff0000),
        new Bitboard(0x00000000ff000000),
        new Bitboard(0x000000ff00000000),
        new Bitboard(0x0000ff0000000000),
        new Bitboard(0x00ff000000000000),
        new Bitboard(0xff00000000000000)
    };

    public static Bitboard[] Column = {
        new Bitboard(0x0101010101010101),
        new Bitboard(0x0202020202020202),
        new Bitboard(0x0404040404040404),
        new Bitboard(0x0808080808080808),
        new Bitboard(0x1010101010101010),
        new Bitboard(0x2020202020202020),
        new Bitboard(0x4040404040404040),
        new Bitboard(0x8080808080808080)
    };

    public static Bitboard[] KnightAttacks = new Bitboard[64];
    public static Bitboard[] KingAttacks = new Bitboard[64];

    static Masks() {
        // Initialize knight and king attack tables
        for (int i = 0; i < 64; i++) {
            Bitboard attacks = new Bitboard(0);
            int x = i % 8;
            int y = i / 8;

            // Knight moves
            foreach (var (dx, dy) in new[] { (1, 2), (2, 1), (-1, 2), (-2, 1), (1, -2), (2, -1), (-1, -2), (-2, -1) }) {
                int nx = x + dx;
                int ny = y + dy;
                if (nx >= 0 && nx < 8 && ny >= 0 && ny < 8) {
                    attacks.SetBit(ny * 8 + nx);
                }
            }
            KnightAttacks[i] = attacks;

            // King moves
            attacks = new Bitboard(0);
            for (int dx = -1; dx <= 1; dx++) {
                for (int dy = -1; dy <= 1; dy++) {
                    if (dx == 0 && dy == 0) continue;
                    int nx = x + dx;
                    int ny = y + dy;
                    if (nx >= 0 && nx < 8 && ny >= 0 && ny < 8) {
                        attacks.SetBit(ny * 8 + nx);
                    }
                }
            }
            KingAttacks[i] = attacks;
        }
    }
}