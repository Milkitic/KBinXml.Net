using System;
using System.Xml;

namespace KbinXml.Net;

public static partial class KbinConverter
{
    private static void WriteTree(ref WriteContext context, XmlDocument document)
    {
        var root = document.DocumentElement;
        if (root == null) return;

        XmlNode node = root;
        while (true)
        {
            if (node is XmlElement element)
            {
                context.FlushPendingData();
                if (element.HasAttributes)
                {
                    var attributes = element.Attributes;
                    for (var i = 0; i < attributes.Count; i++)
                    {
                        var attr = attributes[i];
                        context.AddAttribute(attr.Name, attr.Value);
                    }
                }

                context.StartElement(element.Name);
                if (element.FirstChild is { } first)
                {
                    node = first;
                    continue;
                }

                context.EndElement();
            }
            else if (node.NodeType == XmlNodeType.Text)
            {
                context.PendingValue = node.Value.AsMemory();
            }

            while (true)
            {
                if (node == root) return;
                if (node.NextSibling is { } next)
                {
                    node = next;
                    break;
                }

                node = node.ParentNode!;
                context.EndElement();
            }
        }
    }
}
