using LocalExile.Client.Sdk.Engine;

namespace FilthyCheater.Core;

/// <summary>Plays the game's own sounds at Core > Volume.</summary>
public sealed class SoundController
{
    readonly IAudioService _audio;
    readonly CoreSettings _settings;

    internal SoundController(IAudioService audio, CoreSettings settings) => (_audio, _settings) = (audio, settings);

    /// <summary>"alert", "attention", "danger", "treasure" and the other names of ExileApi's sounds, or a sound file of the game.</summary>
    public void PlaySound(string name)
    {
        string file = name switch
        {
            "alert" => Filter(1),
            "attention" => Filter(2),
            "danger" => Filter(3),
            "treasure" => Filter(6),
            "beast" => Filter(4),
            "bomb" => Filter(5),
            "corrupted" => Filter(7),
            "elemental" => Filter(8),
            "inception" => Filter(9),
            "physical" => Filter(10),
            "volatile" => Filter(11),
            _ => name,
        };
        if (_settings.Volume > 0) _audio.PlaySoundFile(file, _settings.Volume / 100f);

        static string Filter(int n) => $"Audio/Sound Effects/Misc/ItemFilter/AlertSound_{n:00}.ogg";
    }
}
