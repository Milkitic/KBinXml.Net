using System;
using System.Text;

namespace KbinXml.Net.Internal.Providers;

internal abstract class WriterProvider : IDisposable
{
    protected readonly Encoding Encoding;

    public WriterProvider(Encoding encoding)
    {
        Encoding = encoding;
    }

    public abstract void WriteStartDocument();
    public abstract void WriteElementValue(string? value);
    public abstract void WriteAttribute(string name, string value);
    public abstract void WriteStartElement(string elementName);
    public abstract void WriteEndElement();
    public abstract object GetResult();

    public virtual void WriteLeaf(string name, string type, string value)
    {
        WriteStartElement(name);
        WriteAttribute(Constants.TypeAttribute, type);
        WriteElementValue(value);
        WriteEndElement();
    }

    public virtual void Dispose()
    {
    }
}