using Avalonia.Controls;

namespace Twigline
{
    /// <summary>A border whose rounded corners also cut off the corners of what is inside.</summary>
    public class Card : Border
    {
        public Card() { ClipToBounds = true; }
    }
}
