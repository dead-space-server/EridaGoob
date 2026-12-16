// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Erida.Construction.UI;

public sealed partial class EridaConstructionWindow
{
    private const int TimelineGap = 8;
    private const int MarkerWidth = 32;
    private const int MarkerHeight = 28;
    private const int ActionIconSize = 38;
    private const int MaterialIconSize = 28;
    private const int NoteIconSize = 20;
    private const int BaseConditionIndent = 4;
    private const float GuideResponseTimeout = 5f;
    private static readonly Color RecipeTextBackground = Color.FromHex("#252631");
    private static readonly Color GuideAccentBackground = Color.FromHex("#393344");
    private static readonly Color TimelineRailColor = StyleNano.NanoGold.WithAlpha(0.42f);
    private float _guideWait;

    internal void ShowGuideLoading()
    {
        _guideWait = GuideResponseTimeout;
        Steps.RemoveAllChildren();
        SetGuideStatus("erida-construction-guide-loading");
    }

    private void UpdateGuideTimeout(float deltaSeconds)
    {
        if (_guideWait <= 0)
            return;

        _guideWait -= deltaSeconds;
        if (_guideWait <= 0)
            SetGuideStatus("erida-construction-guide-no-response");
    }

    private void SetGuideStatus(LocId status)
    {
        GuideStatus.Visible = true;
        GuideStatus.SetMessage(Loc.GetString(status));
        RecipeBody.InvalidateMeasure();
        DetailScroll.RefreshLayout();
    }

    internal void SetSteps(IReadOnlyList<RecipeStep> preparation, IReadOnlyList<RecipeStep> steps)
    {
        _guideWait = 0;
        Steps.RemoveAllChildren();
        if (preparation.Count == 0 && steps.Count == 0)
        {
            SetGuideStatus("erida-construction-guide-unavailable");
            return;
        }

        GuideStatus.Visible = false;
        var timeline = new GuideTimeline();
        Steps.AddChild(timeline);
        if (preparation.Count > 0)
            timeline.AddRow(MakePreparation(preparation), 1, preparation: true);

        var notes = MakeGuideColumn(2);
        foreach (var step in steps)
        {
            if (step.Number is not { } number)
            {
                notes.AddChild(MakeGuideNote(step));
                continue;
            }

            var text = MakeGuideColumn(2);
            text.AddChild(MakeGuideText(step.Text));
            if (notes.ChildCount > 0)
            {
                text.AddChild(notes);
                notes = MakeGuideColumn(2);
            }

            timeline.AddRow(MakeGuideRow(step.Icon, text, ActionIconSize), number);
        }

        if (notes.ChildCount > 0)
            timeline.AddRow(MakeGuideRow(null, notes, ActionIconSize));

        RecipeBody.InvalidateMeasure();
        DetailScroll.RefreshLayout();
    }

    private static PanelContainer MakePreparation(IReadOnlyList<RecipeStep> preparation)
    {
        var content = MakeGuideColumn(4);
        content.AddChild(new Label
        {
            Text = Loc.GetString("erida-construction-preparation"),
            FontColorOverride = CatalogTitleText,
            StyleClasses = { StyleClass.LabelKeyText },
        });

        BoxContainer? materialText = null;
        foreach (var line in preparation)
        {
            if (line.Indent > 0 && materialText != null)
            {
                materialText.AddChild(MakeGuideNote(line));
                continue;
            }

            materialText = MakeGuideColumn(2);
            materialText.AddChild(line.Indent > 0 ? MakeGuideNote(line) : MakeGuideText(line.Text));
            var icon = line.Indent > 0 ? null : line.Icon;
            content.AddChild(MakeGuideRow(icon, materialText, MaterialIconSize));
        }

        var background = new StyleBoxFlat(RecipeTextBackground);
        background.SetContentMarginOverride(StyleBox.Margin.All, TimelineGap);
        return new PanelContainer { PanelOverride = background, Children = { content } };
    }

    private static BoxContainer MakeGuideColumn(int gap)
    {
        return new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = gap };
    }

    private static BoxContainer MakeGuideRow(Texture? texture, Control text, int iconSize)
    {
        Control icon = texture == null
            ? new Control()
            : new PanelContainer
            {
                PanelOverride = new StyleBoxFlat(IconBackground),
                Children =
                {
                    new TextureRect
                    {
                        Texture = texture,
                        CanShrink = true,
                        Stretch = TextureRect.StretchMode.KeepAspectCentered,
                        Margin = new Thickness(3),
                    },
                },
            };
        icon.SetSize = new Vector2(iconSize);
        icon.VerticalAlignment = VAlignment.Center;
        text.HorizontalExpand = true;
        text.VerticalAlignment = VAlignment.Center;
        return new BoxContainer
        {
            SeparationOverride = TimelineGap,
            Children = { icon, text },
        };
    }

    private static Control MakeGuideNote(RecipeStep note)
    {
        var label = MakeGuideText(note.Text, GuideNoteColor);
        var control = note.Icon == null ? (Control) label : MakeGuideRow(note.Icon, label, NoteIconSize);
        control.Margin = new Thickness(Math.Max(0, note.Indent - BaseConditionIndent), 0, 0, 0);
        return control;
    }

    private static RichTextLabel MakeGuideText(string message, Color? color = null)
    {
        var label = new RichTextLabel { HorizontalExpand = true };
        label.SetMessage(message, color);
        return label;
    }

    private sealed class GuideTimeline : EridaConstructionMeasuredStack
    {
        private Control? _firstMarker;
        private Control? _lastMarker;

        public GuideTimeline()
        {
            SeparationOverride = TimelineGap;
        }

        public void AddRow(Control content, int? number = null, bool preparation = false)
        {
            Control marker = new Control { SetWidth = MarkerWidth };
            if (number is { } stepNumber)
            {
                marker = new PanelContainer
                {
                    PanelOverride = new StyleBoxFlat(GuideAccentBackground)
                    {
                        BorderColor = preparation ? StyleNano.NanoGold : TimelineRailColor,
                        BorderThickness = new Thickness(1),
                    },
                    SetSize = new Vector2(MarkerWidth, MarkerHeight),
                    VerticalAlignment = preparation ? VAlignment.Top : VAlignment.Center,
                    Margin = preparation ? new Thickness(0, TimelineGap, 0, 0) : default,
                    Children =
                    {
                        new Label
                        {
                            Text = stepNumber.ToString(),
                            Align = Label.AlignMode.Center,
                            VAlign = Label.VAlignMode.Center,
                            FontColorOverride = CatalogTitleText,
                            StyleClasses = { StyleClass.LabelKeyText },
                        },
                    },
                };
                _firstMarker ??= marker;
                _lastMarker = marker;
            }

            content.HorizontalExpand = true;
            AddChild(new BoxContainer
            {
                SeparationOverride = TimelineGap,
                Children = { marker, content },
            });
        }

        protected override void Draw(DrawingHandleScreen handle)
        {
            if (_firstMarker == null || _lastMarker == null || _firstMarker == _lastMarker)
                return;

            var origin = GlobalPixelPosition;
            var start = _firstMarker.GlobalPixelPosition - origin;
            var end = _lastMarker.GlobalPixelPosition - origin;
            var top = start.Y + _firstMarker.PixelHeight / 2f;
            var bottom = end.Y + _lastMarker.PixelHeight / 2f;
            var width = Math.Max(1, MathF.Round(2 * UIScale));
            var left = MathF.Round(start.X + (_firstMarker.PixelWidth - width) / 2f);
            handle.DrawRect(UIBox2.FromDimensions(left, top, width, bottom - top), TimelineRailColor);
        }
    }

    internal sealed record RecipeStep(string Text, Texture? Icon, int? Number, int Indent);
}
