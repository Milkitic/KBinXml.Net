namespace KbinXml.Net.Internal;

internal static class Constants
{
#if NET8_0_OR_GREATER
    internal static readonly System.Buffers.SearchValues<char> XmlNameChars =
        System.Buffers.SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_.-");
#endif

    internal const byte ArrayFlag = 0x40;
    internal const string TypeAttribute = "__type";
    internal const string CountAttribute = "__count";
    internal const string SizeAttribute = "__size";

    internal const int MaxValueChars = 8 * 1024 * 1024;
    internal const int MaxStackLength = 257;
}