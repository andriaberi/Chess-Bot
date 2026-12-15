namespace Chess.App.UI;

using Raylib_cs;

class SoundManager {
    private static readonly Dictionary<string, Sound> sounds = new() {
        { "Capture", Raylib.LoadSound("Resources/Sounds/Capture.mp3") },
        { "Castle", Raylib.LoadSound("Resources/Sounds/Castle.mp3") },
        { "Check", Raylib.LoadSound("Resources/Sounds/Check.mp3") },
        { "Game-Over", Raylib.LoadSound("Resources/Sounds/Game-Over.mp3") },
        { "Move", Raylib.LoadSound("Resources/Sounds/Move.mp3") },
        { "Promotion", Raylib.LoadSound("Resources/Sounds/Promote.mp3") },
        { "Illegal", Raylib.LoadSound("Resources/Sounds/Illegal.mp3") },
    };

    public static void Play(string sound) {
        Raylib.PlaySound(sounds[sound]);
    }
}