// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Construction.UI;

public sealed class EridaConstructionScroll : Container
{
    private const float RailWidth = 10;
    private readonly ScrollViewport _viewport = new();
    private readonly VScrollBar _bar = new() { SetWidth = RailWidth };
    private Vector2? _lastLayoutSize;
    private float _viewportWidth;

    public bool HideBarWhenFits { get; set; }

    internal event Action<float>? LayoutUpdating;
    internal event Action<float, float>? ViewportChanged;

    public EridaConstructionScroll()
    {
        MouseFilter = MouseFilterMode.Pass;
        AddChild(_viewport);
        AddChild(_bar);
        _bar.OnValueChanged += _ => InvalidateArrange();
        XamlChildren = _viewport.Children;
    }

    internal void ScrollToTop()
    {
        _bar.Value = 0;
    }

    internal void RefreshLayout()
    {
        _lastLayoutSize = null;
        _viewport.InvalidateMeasure();
        InvalidateArrange();
    }

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        return new Vector2(HideBarWhenFits ? 0 : RailWidth, 0);
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        LayoutUpdating?.Invoke(finalSize.Y);

        var height = finalSize.Y;
        if (_lastLayoutSize != finalSize || !_viewport.IsMeasureValid)
        {
            _viewportWidth = Math.Max(0, finalSize.X - (HideBarWhenFits ? 0 : RailWidth));
            _viewport.Measure(new Vector2(_viewportWidth, float.PositiveInfinity));
            if (HideBarWhenFits && _viewport.DesiredSize.Y > height)
            {
                _viewportWidth = Math.Max(0, finalSize.X - RailWidth);
                _viewport.Measure(new Vector2(_viewportWidth, float.PositiveInfinity));
            }

            _lastLayoutSize = finalSize;
        }

        var contentHeight = _viewport.DesiredSize.Y;
        var canScroll = contentHeight > height;
        _bar.Visible = canScroll || !HideBarWhenFits;
        _bar.MouseFilter = canScroll ? MouseFilterMode.Pass : MouseFilterMode.Ignore;
        _bar.Modulate = canScroll ? Color.White : Color.White.WithAlpha(0.35f);

        var page = Math.Max(1, height);
        var max = Math.Max(page, contentHeight);
        var target = _bar.ValueTarget;
        if (page < _bar.Page)
            _bar.Page = page;
        _bar.MaxValue = max;
        _bar.Page = page;
        _bar.ValueTarget = target;

        _viewport.Offset = Math.Clamp(_bar.Value, 0, max - page);
        ViewportChanged?.Invoke(_viewport.Offset, height);
        _viewport.Arrange(UIBox2.FromDimensions(0, 0, _viewportWidth, height));
        if (_bar.Visible)
        {
            _bar.Measure(finalSize);
            _bar.Arrange(UIBox2.FromDimensions(_viewportWidth, 0, Math.Min(RailWidth, finalSize.X), height));
        }
        return finalSize;
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        if (_bar.MaxValue <= _bar.Page)
            return;

        _bar.ValueTarget -= args.Delta.Y * 56;
        args.Handle();
    }

    private sealed class ScrollViewport : Container
    {
        private float _offset;

        public float Offset
        {
            get => _offset;
            set
            {
                if (_offset == value)
                    return;

                _offset = value;
                InvalidateArrange();
            }
        }

        public ScrollViewport()
        {
            RectClipContent = true;
        }

        protected override Vector2 MeasureOverride(Vector2 availableSize)
        {
            var size = Vector2.Zero;
            foreach (var child in Children)
            {
                child.Measure(availableSize);
                size = Vector2.Max(size, child.DesiredSize);
            }

            return size;
        }

        protected override Vector2 ArrangeOverride(Vector2 finalSize)
        {
            var constraint = new Vector2(finalSize.X, float.PositiveInfinity);
            foreach (var child in Children)
            {
                child.Measure(constraint);
                var height = Math.Max(finalSize.Y, child.DesiredSize.Y);
                child.Arrange(UIBox2.FromDimensions(0, -Offset, finalSize.X, height));
            }

            return finalSize;
        }
    }
}
