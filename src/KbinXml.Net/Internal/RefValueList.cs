using System;
using System.Buffers;
using System.Runtime.CompilerServices;

namespace KbinXml.Net.Internal;

// 仅在出现普通属性时租用数组。归还时清理对属性名和值的引用。
internal struct RefValueList<T> : IDisposable
{
    private T[]? _items;
    public int Count { get; private set; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Add(T item)
    {
        if (_items == null || Count == _items.Length) Grow();
        _items![Count++] = item;
    }

    public readonly Span<T> AsSpan() => _items.AsSpan(0, Count);

    public void Clear()
    {
        AsSpan().Clear();
        Count = 0;
    }

    private void Grow()
    {
        var array = ArrayPool<T>.Shared.Rent(_items == null ? 8 : checked(Count * 2));
        if (_items != null)
        {
            AsSpan().CopyTo(array);
            ArrayPool<T>.Shared.Return(_items, clearArray: true);
        }
        _items = array;
    }

    public void Dispose()
    {
        if (_items != null)
            ArrayPool<T>.Shared.Return(_items, clearArray: true);
        this = default;
    }
}
