using PoeRedux.Models;
using static PoeRedux.Services.Phrase;

namespace PoeRedux.Services;

/// <summary>The chosen game is not the one to work on this game file as. Nothing was written.</summary>
/// <param name="fileGame">The game the file is from, when the file itself told.</param>
public sealed class WrongGameException(Phrase said, PoeGame? fileGame = null) : SaidException(said)
{
    public PoeGame? FileGame { get; } = fileGame;

    /// <summary>What to tell someone who chose <paramref name="chosen"/> and a file of <paramref name="file"/>.</summary>
    public static Phrase TextFor(PoeGame chosen, PoeGame file) =>
        T($"This is a {LongName(file)} file. Switch to {ShortName(file)}, or choose the {ShortName(chosen)} file.");

    public static string ShortName(PoeGame game) => game == PoeGame.PoE2 ? "PoE 2" : "PoE 1";
    public static string LongName(PoeGame game) => game == PoeGame.PoE2 ? "Path of Exile 2" : "Path of Exile 1";
}
