using CardGame.Rules;

namespace CardGame.Web;

/// <summary>Finds card art. Save a picture as wwwroot/art/{card id}.webp (or .png, .jpg) and it appears on the card.</summary>
public sealed class CardArt(IWebHostEnvironment environment)
{
    private static readonly string[] Extensions = ["webp", "png", "jpg"];

    public string? UrlFor(GameCard card) => Extensions
        .Select(extension => $"art/{card.Art ?? card.Id}.{extension}")
        .FirstOrDefault(path => environment.WebRootFileProvider.GetFileInfo(path).Exists);
}
