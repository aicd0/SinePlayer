// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System.Runtime.InteropServices;

using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Text;

using SinePlayer.Core.Common.ErrorHandling;
using SinePlayer.Core.Playback.Abstractions;
using SinePlayer.Core.Playback.Abstractions.Decode;
using SinePlayer.Core.Playback.Abstractions.Info;
using SinePlayer.Core.Playback.Abstractions.Registry;
using SinePlayer.Core.Playback.Abstractions.Render;
using SinePlayer.Core.Playback.Backends.Direct3D11;
using SinePlayer.Core.Playback.Backends.Win2D;
using SinePlayer.Core.Playback.Subtitle;

using Windows.UI;

namespace SinePlayer.Core.Tests.Playback;

/// <summary>
/// The subtitle renderer that puts words on screen: Win2D over Direct2D and DirectWrite, into a swap chain of its own. What
/// is checkable without looking at a screen is that it can build its surface, take a cue, take an empty set, survive a
/// resize and hand the host a native swap chain, and how the drawing it hands over lands on the target — the drawing itself
/// is <see cref="Win2DSubtitleLayer"/>'s, so it is driven there.
/// </summary>
[TestFixture]
public class Win2DSubtitleRendererTests
{
    private static CanvasDevice? _detachedDevice;

    private static D3D11Device? _detachedDeviceOwner;

    private static readonly SubtitleFontSnapshot _emptyFonts = SubtitleFontCatalog.Resolve([]);
    /// <summary>
    /// Both kinds of cue are drawn by the same renderer, and the kind is part of the signature: a chain assembled for text
    /// must not be kept when the same track is replaced by one carrying pictures. A format neither knows is refused here
    /// rather than at the first drawing.
    /// </summary>
    [Test]
    public void OffersItselfForTextAndBitmapCues()
    {
        Win2DSubtitleRendererFactory factory = new();

        using (Assert.EnterMultipleScope())
        {
            OperationResult<IComponentCreator<ISubtitleRenderer>> text = factory.Create(Stream(), SubtitleCueFormat.Ass);
            Assert.That(text.IsSuccessful, Is.True, text.Message);
            Assert.That(text.Result.Signature, Does.Contain("ass"), "the format is part of what the signature names");

            OperationResult<IComponentCreator<ISubtitleRenderer>> bitmap = factory.Create(Stream(), SubtitleCueFormat.BitmapBgra);
            Assert.That(bitmap.IsSuccessful, Is.True, bitmap.Message);
            Assert.That(bitmap.Result.Signature, Does.Contain("bitmap"), "and a picture is a different renderer to keep");
            Assert.That(bitmap.Result.Signature, Is.Not.EqualTo(text.Result.Signature));

            OperationResult<IComponentCreator<ISubtitleRenderer>> refused = factory.Create(Stream(), (SubtitleCueFormat)99);
            Assert.That(refused.IsSuccessful, Is.False, "a kind of cue this renderer does not know is refused, not guessed at");
        }
    }

    [Test]
    public void BuildsASurfaceAndDrawsIntoIt()
    {
        RecordingTarget target = new(640, 360, 1.0);
        using Win2DSubtitleRenderer renderer = new();

        OperationResult configured = renderer.Configure(Setup(Stream(), [], target));
        if (!configured.IsSuccessful)
        {
            Assert.Ignore($"This machine has no usable graphics device: {configured.Message}");
        }

        Assert.That(target.Attached, Is.Not.Zero, "the host has to be handed a native swap chain to compose");

        SubtitleCue cue = new()
        {
            Start = TimeSpan.Zero,
            End = TimeSpan.FromSeconds(2),
            Text = "0,Default,,0,0,0,,Two\\Nlines",
        };

        OperationResult drawn;
        try
        {
            drawn = renderer.Show((List<SubtitleCue>)[cue], TimeSpan.Zero, SubtitlePresentation.Identity);
        }
        finally
        {
            cue.Dispose();
        }

        Assert.That(drawn.IsSuccessful, Is.True, drawn.Message);
    }

    [Test]
    public void DrawsAnEmptySetAsAnEmptyFrame()
    {
        // "Nothing is on screen" is a drawing too: the panel is composed over the picture, so the frame has to be
        // presented transparent rather than simply not drawn.
        RecordingTarget target = new(320, 180, 1.0);
        using Win2DSubtitleRenderer renderer = new();

        OperationResult configured = renderer.Configure(Setup(Stream(), [], target));
        if (!configured.IsSuccessful)
        {
            Assert.Ignore($"This machine has no usable graphics device: {configured.Message}");
        }

        OperationResult cleared = renderer.Show([], TimeSpan.Zero, SubtitlePresentation.Identity);
        Assert.That(cleared.IsSuccessful, Is.True, cleared.Message);
    }

    [Test]
    public void TakesANewSurfaceSizeWhilePlaying()
    {
        RecordingTarget target = new(640, 360, 1.0);
        using Win2DSubtitleRenderer renderer = new();

        OperationResult configured = renderer.Configure(Setup(Stream(), [], target));
        if (!configured.IsSuccessful)
        {
            Assert.Ignore($"This machine has no usable graphics device: {configured.Message}");
        }

        nint attached = target.Attached;
        target.SetSize(800, 600);
        target.RaiseSizeChanged();

        SubtitleCue cue = new()
        {
            Start = TimeSpan.Zero,
            End = TimeSpan.FromSeconds(2),
            Text = "0,Default,,0,0,0,,After a resize",
        };

        OperationResult drawn;
        try
        {
            drawn = renderer.Show((List<SubtitleCue>)[cue], TimeSpan.Zero, SubtitlePresentation.Identity);
        }
        finally
        {
            cue.Dispose();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(drawn.IsSuccessful, Is.True, drawn.Message);
            Assert.That(target.Attached, Is.Not.EqualTo(attached), "a chain Win2D has drawn into cannot be resized, so the panel is handed a new one");
        }
    }

    [Test]
    public void CarriesAPlacementWithoutLeavingTheSurface()
    {
        // An adjustment big enough to push the text off the edge is cut back rather than obeyed: subtitles are adjusted
        // to be read, and a surface that later shrinks must not strand them.
        RecordingTarget target = new(400, 200, 1.0);
        using Win2DSubtitleRenderer renderer = new();

        OperationResult configured = renderer.Configure(Setup(Stream(), [], target));
        if (!configured.IsSuccessful)
        {
            Assert.Ignore($"This machine has no usable graphics device: {configured.Message}");
        }

        SubtitleCue cue = new()
        {
            Start = TimeSpan.Zero,
            End = TimeSpan.FromSeconds(2),
            Text = "0,Default,,0,0,0,,Off the edge",
        };

        OperationResult drawn;
        try
        {
            drawn = renderer.Show((List<SubtitleCue>)[cue], TimeSpan.Zero, new SubtitlePresentation { OffsetX = -50.0, OffsetY = 50.0 });
        }
        finally
        {
            cue.Dispose();
        }

        Assert.That(drawn.IsSuccessful, Is.True, drawn.Message);
    }

    [Test]
    public void PutsPixelsOnTheSurfaceAndTakesThemAwayAgain()
    {
        // The point of the whole backend: words become pixels, and an empty set leaves none. A call that succeeds while
        // drawing nothing looks exactly like a working one from the outside, which is why the pixels are read back here —
        // against an offscreen target, since a presented swap chain cannot be read after the fact.
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 480;
            const int height = 200;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            SubtitleCue cue = new()
            {
                Start = TimeSpan.Zero,
                End = TimeSpan.FromSeconds(2),
                Text = "0,Default,,0,0,0,,Visible words",
            };

            try
            {
                using (CanvasDrawingSession session = target.CreateDrawingSession())
                {
                    session.Clear(default(Color));
                    DrawCues(session, device, (List<SubtitleCue>)[cue], SubtitlePresentation.Identity, _emptyFonts, width, height);
                }

                Assert.That(DrawnPixels(target.GetPixelBytes()), Is.GreaterThan(0), "the cue has to reach the target as pixels");

                using (CanvasDrawingSession session = target.CreateDrawingSession())
                {
                    session.Clear(default(Color));
                    DrawCues(session, device, [], SubtitlePresentation.Identity, _emptyFonts, width, height);
                }

                Assert.That(DrawnPixels(target.GetPixelBytes()), Is.Zero, "and an empty set has to leave nothing behind");
            }
            finally
            {
                cue.Dispose();
            }
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>
    /// A host that asks for a size gets that size: the same words cover more rows of the surface when the number grows,
    /// which is the whole of what the setting means.
    /// </summary>
    [Test]
    public void DrawsTheTextAtTheSizeItIsGiven()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        int small = InkRows(device, 480, 240, new SubtitlePresentation { FontSize = 12.0 });
        int large = InkRows(device, 480, 240, new SubtitlePresentation { FontSize = 48.0 });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(small, Is.GreaterThan(0), "the size asked for draws words");
            Assert.That(large, Is.GreaterThan(small * 2), "and four times the size covers several times the rows");
        }
    }

    /// <summary>
    /// Unless a size is fixed, sizes are written against a surface of the reference height (720 in the drawing), so the same
    /// setting draws the words larger on a taller surface and smaller on a shorter one, and what they take of the picture
    /// stays the same. A fixed size is the size named on screen whatever the surface, and its Default is a size of its own
    /// rather than a share of the surface.
    /// </summary>
    [Test]
    public void FollowsTheSurfaceHeightUnlessTheSizeIsFixed()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int reference = 720;
        const int half = reference / 2;

        int atReference = InkRows(device, width, reference, new SubtitlePresentation { FontSize = 32.0 });
        int fixedAtReference = InkRows(device, width, reference, AtFixedSize(32.0));
        int atHalfHeight = InkRows(device, width, half, new SubtitlePresentation { FontSize = 32.0 });
        int doubledAtHalfHeight = InkRows(device, width, half, new SubtitlePresentation { FontSize = 64.0 });
        int fixedAtHalfHeight = InkRows(device, width, half, AtFixedSize(32.0));
        int automaticAtReference = InkRows(device, width, reference, SubtitlePresentation.Identity);
        int automaticAtHalfHeight = InkRows(device, width, half, SubtitlePresentation.Identity);
        int fixedAutomaticAtReference = InkRows(device, width, reference, new SubtitlePresentation { FixedFontSize = true });
        int fixedAutomaticAtHalfHeight = InkRows(device, width, half, new SubtitlePresentation { FixedFontSize = true });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(atReference, Is.GreaterThan(0), "the words are drawn");
            Assert.That(atReference, Is.EqualTo(fixedAtReference).Within(1),
                "a size named is the size it is on a surface of the reference height");
            Assert.That(atReference / (double)atHalfHeight, Is.EqualTo(2.0).Within(0.35), "half the height is half the size");
            Assert.That(doubledAtHalfHeight, Is.EqualTo(atReference).Within(1), "twice the number at half the height is that same size");
            Assert.That(fixedAtHalfHeight, Is.EqualTo(atReference).Within(1), "a fixed size stays the size named on any surface");
            Assert.That(automaticAtReference, Is.GreaterThan(automaticAtHalfHeight), "an automatic size follows the surface");
            Assert.That(fixedAutomaticAtReference, Is.EqualTo(fixedAutomaticAtHalfHeight).Within(1),
                "unless the size is fixed, in which case Default is a size of its own");
        }
    }

    /// <summary>
    /// The words are drawn in the colour the host names, and in white when it names none: the setting is the whole of what
    /// that colour means, so nothing else may decide it.
    /// </summary>
    [Test]
    public void DrawsTheWordsInTheColourItIsGiven()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 200;

        Color named = InkColour(RenderInk(device, width, height, AtFixedSize(32.0) with { FontColor = Color.FromArgb(255, 255, 0, 0) }));
        Color unnamed = InkColour(RenderInk(device, width, height, AtFixedSize(32.0)));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(named, Is.EqualTo(Color.FromArgb(255, 255, 0, 0)), "the colour the host names is the colour of the words");
            Assert.That(unnamed, Is.EqualTo(Color.FromArgb(255, 255, 255, 255)), "and none named is the white the words have always been");
        }
    }

    /// <summary>
    /// Opacity fades the whole drawing rather than the colour of its ink: at half, every pixel of the words is half as
    /// present as it was, which is what a slider from 0 to 100 has to mean.
    /// </summary>
    [Test]
    public void DrawsTheWordsAtTheOpacityItIsGiven()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 200;

        int opaque = InkAlpha(RenderInk(device, width, height, AtFixedSize(32.0)));
        int faded = InkAlpha(RenderInk(device, width, height, AtFixedSize(32.0) with { Opacity = 0.5 }));
        int gone = InkAlpha(RenderInk(device, width, height, AtFixedSize(32.0) with { Opacity = 0.0 }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(opaque, Is.EqualTo(255), "the words are solid to begin with");
            Assert.That(faded, Is.EqualTo(128).Within(2), "half opacity leaves them half as present");
            Assert.That(gone, Is.Zero, "and none leaves nothing at all");
        }
    }

    /// <summary>
    /// The shadow is the words drawn again, offset and behind everything else: turning it on adds ink around them, and the
    /// ink it adds is the colour it was given. Without it the picture is what it was before the setting existed.
    /// </summary>
    [Test]
    public void DrawsTheShadowBehindTheWordsWhenItIsTurnedOn()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 240;

        var shadowColour = Color.FromArgb(255, 0, 128, 0);
        SubtitlePresentation bare = AtFixedSize(32.0);
        SubtitlePresentation shadowed = bare with { ShadowEnabled = true, ShadowColor = shadowColour };

        int barePixels = InkPixels(device, width, height, bare);
        int shadowedPixels = InkPixels(device, width, height, shadowed);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(barePixels, Is.GreaterThan(0), "the words alone are drawn");
            Assert.That(HasColour(device, width, height, bare, shadowColour), Is.False, "words without a shadow carry no shadow colour");
            Assert.That(shadowedPixels, Is.GreaterThan(barePixels), "a shadow adds ink around them");
            Assert.That(HasColour(device, width, height, shadowed, shadowColour), Is.True, "and the ink it adds is the colour the host named");
        }
    }

    /// <summary>
    /// The border casts the shadow too: the shadow is the whole outlined shape moved rather than the bare glyphs, so a
    /// border wider than the shadow's offset still leaves a shadow around itself instead of covering every trace of it.
    /// </summary>
    [Test]
    public void ShadowsTheBorderAsWellAsTheWords()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        var shadowColour = Color.FromArgb(255, 0, 128, 0);

        // Six pixels of border against a shadow offset of 6% of the font size, so the glyphs alone could not show through.
        SubtitlePresentation wide = AtFixedSize(32.0) with { OutlineWidth = 6.0, ShadowEnabled = true, ShadowColor = shadowColour };
        SubtitlePresentation wideWithoutShadow = wide with { ShadowEnabled = false };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HasColour(device, 480, 240, wideWithoutShadow, shadowColour), Is.False, "the border alone is not the shadow");
            Assert.That(HasColour(device, 480, 240, wide, shadowColour), Is.True, "but it casts one of its own");
        }
    }

    /// <summary>
    /// A shadow colour that is not opaque has to be composed once. The shadow is the border and the words together, so
    /// painting them as two separate shapes would compose the colour twice wherever they overlap, and a fifty percent shadow
    /// would show a darker rim at three quarters. The words are drawn opaque here, so the only ink that is neither their
    /// colour nor transparent is the shadow's own.
    /// </summary>
    [Test]
    public void ComposesAHalfTransparentShadowOnlyOnce()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 240;

        SubtitlePresentation presentation = AtFixedSize(32.0) with
        {
            FontColor = Color.FromArgb(255, 255, 255, 255),
            OutlineWidth = 0.5,
            OutlineColor = Color.FromArgb(255, 255, 255, 255),
            ShadowEnabled = true,
            ShadowColor = Color.FromArgb(128, 0, 0, 0),
        };

        byte[] pixels = RenderInk(device, width, height, presentation);
        int composedTwice = 0;
        int shadowed = 0;
        for (int index = 0; index + 3 < pixels.Length; index += 4)
        {
            bool black = pixels[index] == 0 && pixels[index + 1] == 0 && pixels[index + 2] == 0;
            if (!black)
            {
                continue;
            }

            if (pixels[index + 3] > 140)
            {
                composedTwice++;
            }
            else if (pixels[index + 3] > 0)
            {
                shadowed++;
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shadowed, Is.GreaterThan(0), "the shadow is drawn");
            Assert.That(composedTwice, Is.Zero, "and no part of it is laid down twice");
        }
    }

    /// <summary>
    /// The distance is how far the shadow is moved, as a fraction of the font size, so a larger one puts the shadow's ink
    /// further out from the words.
    /// </summary>
    [Test]
    public void MovesTheShadowByTheDistanceItIsGiven()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 240;

        var shadowColour = Color.FromArgb(255, 0, 128, 0);
        SubtitlePresentation near = AtFixedSize(32.0) with
        {
            ShadowEnabled = true,
            ShadowColor = shadowColour,
            ShadowDistance = 0.1,
        };
        SubtitlePresentation far = near with { ShadowDistance = 0.3 };

        int nearRight = RightOfColour(device, width, height, near, shadowColour);
        int farRight = RightOfColour(device, width, height, far, shadowColour);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(nearRight, Is.GreaterThan(0), "the shadow is drawn");
            Assert.That(farRight, Is.GreaterThan(nearRight), "and a larger distance sets it further out");
        }
    }

    /// <summary>The rightmost column of the drawing that carries exactly the colour given, or -1 when it carries none.</summary>
    private static SubtitleRenderSetup Setup(SubtitleStreamInfo stream, IReadOnlyList<MediaAttachment> attachments, IVideoRenderTarget target)
    {
        SubtitleFontCatalog.SetFontPaths([]);
        return new SubtitleRenderSetup
        {
            Stream = stream,
            Attachments = attachments,
            Target = target,
        };
    }
    private static int RightOfColour(CanvasDevice device, int width, int height, SubtitlePresentation presentation, Color colour)
    {
        byte[] pixels = RenderInk(device, width, height, presentation);
        int right = -1;
        for (int index = 0; index + 3 < pixels.Length; index += 4)
        {
            if (pixels[index] == colour.B && pixels[index + 1] == colour.G && pixels[index + 2] == colour.R && pixels[index + 3] == colour.A)
            {
                right = Math.Max(right, (index / 4) % width);
            }
        }

        return right;
    }

    /// <summary>
    /// An anchor the host names places the words there whatever the cue says, at any of the nine positions; a host that
    /// names none leaves the decision to the cue, which is bottom centre for a cue that states no alignment at all.
    /// </summary>
    [Test]
    public void PlacesTheWordsAtTheAnchorTheHostNames()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 240;
        const string word = "0,Default,,0,0,0,,Visible words";

        SubtitlePresentation free = AtFixedSize(24.0);

        (int _, int freeTop, int _, int freeBottom) = InkBounds(RenderInk(device, width, height, free, word), width, height);
        (int topLeftLeft, int topLeftTop, int _, int _) = InkBounds(
            RenderInk(device, width, height, free with { TextAlignment = SubtitleTextAlignment.TopLeft }, word), width, height);
        (int _, int topRightTop, int topRightRight, int _) = InkBounds(
            RenderInk(device, width, height, free with { TextAlignment = SubtitleTextAlignment.TopRight }, word), width, height);
        (int centreLeft, int centreTop, int centreRight, int centreBottom) = InkBounds(
            RenderInk(device, width, height, free with { TextAlignment = SubtitleTextAlignment.MiddleCenter }, word), width, height);
        (int _, int bottomTop, int _, int bottomBottom) = InkBounds(
            RenderInk(device, width, height, free with { TextAlignment = SubtitleTextAlignment.BottomCenter }, word), width, height);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(freeTop, Is.GreaterThan(centreBottom), "a cue that states no alignment sits below the middle");
            Assert.That(height - freeBottom, Is.EqualTo(height - bottomBottom).Within(4), "and where bottom centre puts it");
            Assert.That(topLeftTop, Is.LessThan(centreTop), "top is above the middle");
            Assert.That(topLeftLeft, Is.LessThan(centreLeft), "left is left of the centre");
            Assert.That(topRightTop, Is.LessThan(centreTop), "top right is at the top");
            Assert.That(topRightRight, Is.GreaterThan(centreRight), "and at the right");
            Assert.That(bottomTop, Is.GreaterThan(centreBottom), "bottom is below the middle");
        }
    }

    /// <summary>
    /// The alignment belongs to each line, not to the cue as a whole: a two-line cue set to the right has both lines ending
    /// at the same edge, and one set to the left has both starting at the same edge. Laying the block out as one means
    /// every line shares the block's left edge, which is right for only one of the three columns.
    /// </summary>
    [Test]
    public void AlignsEachLineRatherThanTheWholeCue()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 240;
        const string twoLines = "0,Default,,0,0,0,,A rather long first line\\NShort";

        SubtitlePresentation free = AtFixedSize(24.0);
        List<(int Top, int Bottom, int Left, int Right)> rightBands = InkBands(
            RenderInk(device, width, height, free with { TextAlignment = SubtitleTextAlignment.BottomRight }, twoLines), width, height);
        List<(int Top, int Bottom, int Left, int Right)> leftBands = InkBands(
            RenderInk(device, width, height, free with { TextAlignment = SubtitleTextAlignment.BottomLeft }, twoLines), width, height);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rightBands, Has.Count.EqualTo(2), "the cue has two lines");
            Assert.That(leftBands, Has.Count.EqualTo(2), "with and without the alignment reversed");
            Assert.That(rightBands[1].Right, Is.EqualTo(rightBands[0].Right).Within(3), "right puts the end of every line on one edge");
            Assert.That(rightBands[1].Right - rightBands[1].Left, Is.LessThan(rightBands[0].Right - rightBands[0].Left),
                "and the short line is the one that moved");
            Assert.That(leftBands[1].Left, Is.EqualTo(leftBands[0].Left).Within(3), "left puts the start of every line on one edge");
            Assert.That(rightBands[0].Right, Is.GreaterThan(leftBands[0].Right), "and the two columns are different places");
        }
    }

    /// <summary>
    /// The zoom the host names multiplies the size the words are drawn at, whatever size the presentation arrived at: it
    /// scales the words rather than the surface they are laid out on, so the cue stays against the edge its alignment puts
    /// it on and only its size changes.
    /// </summary>
    [Test]
    public void ScalesTheWordsByTheZoomItIsGiven()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 300;

        SubtitlePresentation plain = AtFixedSize(24.0);
        SubtitlePresentation twice = plain with { Zoom = 2.0 };

        (int _, int plainTop, int _, int plainBottom) = InkBounds(RenderInk(device, width, height, plain), width, height);
        (int _, int twiceTop, int _, int twiceBottom) = InkBounds(RenderInk(device, width, height, twice), width, height);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plainBottom, Is.GreaterThan(plainTop), "the cue is drawn for this to say anything");
            Assert.That(twiceBottom - twiceTop, Is.EqualTo((plainBottom - plainTop) * 2).Within(4), "twice the zoom is twice the height");
            Assert.That(twiceTop, Is.LessThan(plainTop), "the taller words grow upwards from the edge they are anchored to");
        }
    }

    /// <summary>Whether any pixel of the drawing carries exactly the colour given.</summary>
    private static bool HasColour(CanvasDevice device, int width, int height, SubtitlePresentation presentation, Color colour)
    {
        return CountColour(device, width, height, presentation, colour) > 0;
    }

    /// <summary>How many pixels of the drawing carry exactly the colour given.</summary>
    private static int CountColour(CanvasDevice device, int width, int height, SubtitlePresentation presentation, Color colour)
    {
        byte[] pixels = RenderInk(device, width, height, presentation);
        int count = 0;
        for (int index = 0; index + 3 < pixels.Length; index += 4)
        {
            if (pixels[index] == colour.B && pixels[index + 1] == colour.G && pixels[index + 2] == colour.R && pixels[index + 3] == colour.A)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// A size in device independent pixels, which is what a check of the drawing's own pixels wants: the words are then the
    /// size named rather than a share of the surface, so a small surface still draws them large enough to read a colour from.
    /// </summary>
    private static SubtitlePresentation AtFixedSize(double size)
    {
        return new() { FontSize = size, FixedFontSize = true };
    }

    /// <summary>How many rows of the surface carry ink, drawing one cue with the presentation given.</summary>
    private static int InkRows(CanvasDevice device, int width, int height, SubtitlePresentation presentation)
    {
        byte[] pixels = RenderInk(device, width, height, presentation);
        int rows = 0;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (AlphaAt(pixels, width, x, y) == 0)
                {
                    continue;
                }

                rows++;
                break;
            }
        }

        return rows;
    }

    /// <summary>How many pixels carry ink, drawing one cue with the presentation given.</summary>
    private static int InkPixels(CanvasDevice device, int width, int height, SubtitlePresentation presentation)
    {
        byte[] pixels = RenderInk(device, width, height, presentation);
        int count = 0;
        for (int index = 3; index < pixels.Length; index += 4)
        {
            if (pixels[index] != 0)
            {
                count++;
            }
        }

        return count;
    }

    private static byte[] RenderInk(CanvasDevice device, int width, int height, SubtitlePresentation presentation)
    {
        return RenderInk(device, width, height, presentation, "0,Default,,0,0,0,,Visible words");
    }

    private static byte[] RenderInk(CanvasDevice device, int width, int height, SubtitlePresentation presentation, string text)
    {
        return RenderInk(device, width, height, presentation, text, _emptyFonts);
    }

    private static byte[] RenderInk(CanvasDevice device, int width, int height, SubtitlePresentation presentation, string text, SubtitleFontSnapshot fonts)
    {
        using CanvasRenderTarget target = new(device, width, height, 96.0f);
        using SubtitleCue cue = Cue(text);

        using (CanvasDrawingSession session = target.CreateDrawingSession())
        {
            session.Clear(default(Color));
            DrawCues(session, device, (List<SubtitleCue>)[cue], presentation, fonts, width, height);
        }

        return target.GetPixelBytes();
    }

    private static void DrawCues(CanvasDrawingSession session, CanvasDevice device, IReadOnlyList<SubtitleCue> cues, SubtitlePresentation presentation, SubtitleFontSnapshot fonts, int width, int height, double scale = 1.0)
    {
        SubtitleFontCatalog.SetFontPaths(fonts.ExternalFontPaths);
        using TestSubtitleSurface surface = new(session, device, width, height, scale);
        object participant = new();
        using Win2DSubtitleLayer layer = new(surface, participant);
        layer.SetCues(participant, cues, presentation);
        OperationResult drawn = layer.Draw();
        Assert.That(drawn.IsSuccessful, Is.True, drawn.Message);
    }

    private sealed class TestSubtitleSurface(CanvasDrawingSession session, CanvasDevice device, int width, int height, double scale) : ISubtitleSurface
    {
        public CanvasDevice? CanvasDevice => device;

        public double CompositionScale => scale;

        public OperationResult EnsureSurface()
        {
            return OperationResult.Success();
        }

        public void SetOrder(int order)
        {
        }

        public OperationResult DrawAndPresent(Action<CanvasDrawingSession, int, int> draw)
        {
            draw(session, width, height);
            return OperationResult.Success();
        }

        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Win2D rejects percent-encoded non-ASCII path bytes when realizing a custom font collection, so the URI keeps the
    /// non-ASCII file name literal while still escaping ASCII separators such as '#'.
    /// </summary>
    [Test]
    public void ResolvesAnExternalFontUnderANonAsciiPath()
    {
        string source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "arial.ttf");
        if (!File.Exists(source))
        {
            Assert.Ignore("This machine has no Arial font to copy.");
            return;
        }

        string folder = Path.Combine(Path.GetTempPath(), $"sineplayer fonts #{Guid.NewGuid():N}");
        string path = Path.Combine(folder, "中文字体.ttf");
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            Directory.CreateDirectory(folder);
            File.Copy(source, path);
            SubtitleFontSnapshot fonts = SubtitleFontCatalog.Resolve((string[])[path]);
            string? resolved = Win2DSubtitleLayer.ResolveExternalFontFamily(fonts, new SubtitlePresentation { FontFamily = "Arial" }, 400);
            if (resolved is not { } fontFamily)
            {
                Assert.Fail("The external font did not resolve to a Win2D family string.");
                return;
            }

            using CanvasTextFormat format = new()
            {
                FontFamily = fontFamily,
                FontSize = 32.0f,
                WordWrapping = CanvasWordWrapping.NoWrap,
            };
            using CanvasTextLayout layout = new(device, "Visible words", format, 480.0f, 240.0f);
            Assert.That(layout.LayoutBounds.Width, Is.GreaterThan(0.0));
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// An external font draws through its file URI, and a font file that disappears after the snapshot was taken still
    /// leaves the cue readable through the fallback chain (requested family, then Segoe UI).
    /// </summary>
    [Test]
    public void DrawsWithAnExternalFontAndFallsBackWhenTheFileIsGone()
    {
        string source = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts", "arial.ttf");
        if (!File.Exists(source))
        {
            Assert.Ignore("This machine has no Arial font to copy.");
            return;
        }

        string folder = Path.Combine(Path.GetTempPath(), $"sineplayer fonts #{Guid.NewGuid():N}");
        string path = Path.Combine(folder, "font copy.ttf");
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            Directory.CreateDirectory(folder);
            File.Copy(source, path);
            SubtitleFontSnapshot fonts = SubtitleFontCatalog.Resolve((string[])[path]);
            SubtitlePresentation presentation = AtFixedSize(32.0) with { FontFamily = "Arial" };

            byte[] external = RenderInk(device, 480, 240, presentation, "0,Default,,0,0,0,,External font", fonts);
            Assert.That(DrawnPixels(external), Is.GreaterThan(0), "the external font draws");

            File.Delete(path);
            byte[] fallback = RenderInk(device, 480, 240, presentation, "0,Default,,0,0,0,,Fallback font", fonts);
            Assert.That(DrawnPixels(fallback), Is.GreaterThan(0), "a missing external font falls back and still draws");
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// A border is drawn as a stroke around the glyph outlines, twice the width asked for so that filling the words over
    /// it leaves the width wanted outside them: the picture therefore holds more ink, and more rows of it, once a width
    /// is set.
    /// </summary>
    [Test]
    public void DrawsABorderAroundTheWordsWhenAWidthIsGiven()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        SubtitlePresentation plain = AtFixedSize(24.0);
        SubtitlePresentation bordered = plain with { OutlineWidth = 6.0 };

        int plainPixels = InkPixels(device, 480, 240, plain);
        int borderedPixels = InkPixels(device, 480, 240, bordered);
        int plainRows = InkRows(device, 480, 240, plain);
        int borderedRows = InkRows(device, 480, 240, bordered);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plainPixels, Is.GreaterThan(0), "the words alone are drawn");
            Assert.That(borderedPixels, Is.GreaterThan(plainPixels), "a border adds ink around them");
            Assert.That(borderedRows, Is.GreaterThan(plainRows), "and it reaches above and below them");
        }
    }

    /// <summary>
    /// The border is drawn in the colour the host names, and in black when it names none. The words themselves are left
    /// out of the picture here, so what is read back is the border alone.
    /// </summary>
    [Test]
    public void DrawsTheBorderInTheColourItIsGiven()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        SubtitlePresentation borderOnly = AtFixedSize(32.0) with { FontColor = Color.FromArgb(0, 0, 0, 0), OutlineWidth = 6.0 };

        Color named = InkColour(RenderInk(device, 480, 240, borderOnly with { OutlineColor = Color.FromArgb(255, 0, 128, 0) }));
        Color unnamed = InkColour(RenderInk(device, 480, 240, borderOnly));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(named, Is.EqualTo(Color.FromArgb(255, 0, 128, 0)), "the colour the host names is the colour of the border");
            Assert.That(unnamed, Is.EqualTo(Color.FromArgb(255, 0, 0, 0)), "and none named is the black it has always been");
        }
    }

    /// <summary>
    /// This drawing has no picture-relative coordinates: it lays lines out itself against the surface, so the frame a
    /// script would be placed in changes nothing about where the words go.
    /// </summary>
    [Test]
    public void LaysTheWordsOutAgainstTheSurfaceWhateverThePictureIs()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 240;
        byte[] whole = RenderInk(device, width, height, SubtitlePresentation.Identity);
        byte[] topHalf = RenderInk(device, width, height, SubtitlePresentation.Identity with
        {
            Frame = new SubtitleFrame(0.0, 0.0, 1.0, 0.5),
        });

        (int left, int top, int right, int bottom) = InkBounds(whole, width, height);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(right, Is.GreaterThanOrEqualTo(left), "the cue is drawn for this to say anything");
            Assert.That(bottom, Is.GreaterThan(height / 2), "the words sit at the surface's bottom, not the picture's");
            Assert.That(topHalf, Is.EqualTo(whole), "and the picture's place changes nothing for this drawing");
        }
    }

    /// <summary>The box the ink of a surface-sized frame covers.</summary>
    private static (int Left, int Top, int Right, int Bottom) InkBounds(byte[] pixels, int width, int height)
    {
        int left = int.MaxValue;
        int top = int.MaxValue;
        int right = -1;
        int bottom = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (AlphaAt(pixels, width, x, y) == 0)
                {
                    continue;
                }

                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }

        return right >= left && bottom >= top ? (left, top, right, bottom) : (0, 0, -1, -1);
    }

    /// <summary>
    /// A bitmap cue is drawn where its fractions say, scaled to the surface: the picture of a DVD subtitle arrives as an
    /// image positioned inside the frame it was authored against, and it has to land there rather than at the corner.
    /// </summary>
    [Test]
    public void DrawsABitmapCueWhereItsFractionsSay()
    {
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 400;
            const int height = 200;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            // A quarter of the width, half the height, with its top-left at the centre of the surface.
            using SubtitleCue cue = BitmapCue(left: 0.5, top: 0.5, imageWidth: 0.25, imageHeight: 0.5);

            using (CanvasDrawingSession session = target.CreateDrawingSession())
            {
                session.Clear(default(Color));
                DrawCues(session, device, (List<SubtitleCue>)[cue], SubtitlePresentation.Identity, _emptyFonts, width, height);
            }

            byte[] pixels = target.GetPixelBytes();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(AlphaAt(pixels, width, 250, 150), Is.EqualTo(255), "inside the cue: drawn");
                Assert.That(AlphaAt(pixels, width, 199, 99), Is.Zero, "just outside it: left alone");
                Assert.That(AlphaAt(pixels, width, 5, 5), Is.Zero, "and the corner it was not placed at is empty");
            }
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>
    /// A decoder that does not name its canvas leaves the picture as the only box there is, and the cue is scaled by that
    /// box rather than by the surface: its fractions are read in a box of the picture's shape, fitted into the surface and
    /// sitting on its bottom edge. Read in the surface's box instead, the same cue in a window of another shape than the
    /// picture is scaled one axis at a time, which is what stretching is.
    /// </summary>
    [Test]
    public void FitsABitmapCueToThePictureAndSitsItOnTheSurfacesBottom()
    {
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 400;
            const int height = 400;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            // A 16:9 picture in a square surface: 400 × 225, centred. Only its shape is read, and the box of that shape
            // fitted into this surface is 400 × 225 on the bottom edge, 175 rows down.
            SubtitlePresentation presentation = SubtitlePresentation.Identity with
            {
                Frame = new SubtitleFrame(0.0, 0.21875, 1.0, 0.5625),
            };

            // The middle half of the picture's bottom half, whichever box that is read in.
            using SubtitleCue cue = BitmapCue(left: 0.25, top: 0.5, imageWidth: 0.5, imageHeight: 0.5);

            using (CanvasDrawingSession session = target.CreateDrawingSession())
            {
                session.Clear(default(Color));
                DrawCues(session, device, (List<SubtitleCue>)[cue], presentation, _emptyFonts, width, height);
            }

            (int left, int top, int right, int bottom) = InkBounds(target.GetPixelBytes(), width, height);
            int cueWidth = right - left + 1;
            int cueHeight = bottom - top + 1;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(cueWidth, Is.EqualTo(200).Within(3), "the cue is half the picture's width");
                Assert.That(cueHeight, Is.EqualTo(113).Within(3), "and half its height, not half the surface's");
                Assert.That(bottom, Is.EqualTo(height - 1).Within(2), "the box the cue is read in sits on the bottom edge");
                Assert.That(top, Is.EqualTo(288).Within(3), "so the cue at the picture's bottom starts there");
            }
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>
    /// A bitmap cue too wide for the safe region is centred on it too: pinning it against the left edge would put the
    /// whole of the cue under the chrome on the right, and it is the same clamp the words are placed with.
    /// </summary>
    [Test]
    public void CentresABitmapCueTooWideForTheSafeRegionInsteadOfPinningItToItsLeftEdge()
    {
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 400;
            const int height = 300;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            // Half the surface's width, starting a quarter of the way across, and chrome down both sides that leaves only
            // a quarter of the width between them.
            using SubtitleCue cue = BitmapCue(left: 0.25, top: 0.5, imageWidth: 0.5, imageHeight: 0.25);
            SubtitlePresentation presentation = SubtitlePresentation.Identity with
            {
                Insets = new SubtitleInsets(150.0, 0.0, 150.0, 0.0),
            };

            using (CanvasDrawingSession session = target.CreateDrawingSession())
            {
                session.Clear(default(Color));
                DrawCues(session, device, (List<SubtitleCue>)[cue], presentation, _emptyFonts, width, height);
            }

            (int left, int _, int right, int _) = InkBounds(target.GetPixelBytes(), width, height);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(left, Is.EqualTo(100).Within(2), "the cue keeps the place its fractions name, centred on the region");
                Assert.That(right, Is.EqualTo(299).Within(2), "and reaches past both of its edges");
            }
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>
    /// The zoom grows a bitmap cue about the centre of the rectangle its fractions name, and the safe region is applied to
    /// the result: a cue near an edge stays on that edge instead of sliding with the frame's edges, and what the chrome
    /// covers is answered for the bigger cue — scaling after that clamp would leave it under the bar.
    /// </summary>
    [Test]
    public void ScalesABitmapCueAboutItsOwnCentreRatherThanTheFrames()
    {
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 400;
            const int height = 200;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            // Three quarters of the way down the surface, well away from its centre, which is where a frame-centred zoom
            // would move it.
            using SubtitleCue cue = BitmapCue(left: 0.4, top: 0.75, imageWidth: 0.2, imageHeight: 0.1);

            (int left, int top, int right, int bottom) = DrawBitmapCue(target, device, cue, SubtitlePresentation.Identity, width, height);
            (int zoomedLeft, int zoomedTop, int zoomedRight, int zoomedBottom) = DrawBitmapCue(
                target, device, cue, SubtitlePresentation.Identity with { Zoom = 2.0 }, width, height);
            (int _, int _, int _, int barredBottom) = DrawBitmapCue(target, device, cue, SubtitlePresentation.Identity with
            {
                Zoom = 2.0,
                Insets = new SubtitleInsets(0.0, 0.0, 0.0, 100.0),
            }, width, height);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bottom, Is.GreaterThan(top), "the cue is drawn for this to say anything");
                Assert.That(zoomedRight - zoomedLeft, Is.EqualTo((right - left) * 2).Within(4), "twice the zoom is twice the width");
                Assert.That(zoomedBottom - zoomedTop, Is.EqualTo((bottom - top) * 2).Within(4), "and twice the height");
                Assert.That((zoomedTop + zoomedBottom) / 2.0, Is.EqualTo((top + bottom) / 2.0).Within(2.0),
                    "about the centre of the cue itself, so a cue low on the surface stays low instead of sliding further down");
                Assert.That((zoomedLeft + zoomedRight) / 2.0, Is.EqualTo((left + right) / 2.0).Within(2.0), "and the same across");
                Assert.That(barredBottom, Is.LessThanOrEqualTo(height - 100), "and the bigger cue is the one kept clear of the chrome");
            }
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>Draws one bitmap cue into a surface and reads back where its ink landed.</summary>
    private static (int Left, int Top, int Right, int Bottom) DrawBitmapCue(CanvasRenderTarget target, CanvasDevice device, SubtitleCue cue, SubtitlePresentation presentation, int width, int height)
    {
        using (CanvasDrawingSession session = target.CreateDrawingSession())
        {
            session.Clear(default(Color));
            DrawCues(session, device, (List<SubtitleCue>)[cue], presentation, _emptyFonts, width, height);
        }

        return InkBounds(target.GetPixelBytes(), width, height);
    }

    /// <summary>
    /// A bitmap cue's fractions are read in the canvas the decoder names, not in the picture it is shown over: a scope
    /// picture cut out of a 16:9 disc keeps the 16:9 plane its words were drawn in, and reading them in the picture's box
    /// would scale the cue one axis at a time — 1.34 times too wide for The Return of the King's disc. The canvas is
    /// fitted into the surface and sat on its bottom edge, as the picture's own box is when no canvas is named.
    /// </summary>
    [Test]
    public void ReadsABitmapCueInTheCanvasTheDecoderNamesRatherThanInThePicture()
    {
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 400;
            const int height = 400;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            // A picture of 400 × 268 in the middle of the square, and the 1920 × 1080 plane its words were authored in.
            SubtitlePresentation presentation = SubtitlePresentation.Identity with
            {
                Frame = new SubtitleFrame(0.0, 0.165, 1.0, 0.67),
            };

            // The middle half of the bottom half of the canvas: 200 × 112.5, on the surface's bottom edge.
            using SubtitleCue cue = BitmapCue(left: 0.25, top: 0.5, imageWidth: 0.5, imageHeight: 0.5, canvasWidth: 1920, canvasHeight: 1080);

            using (CanvasDrawingSession session = target.CreateDrawingSession())
            {
                session.Clear(default(Color));
                DrawCues(session, device, (List<SubtitleCue>)[cue], presentation, _emptyFonts, width, height);
            }

            (int left, int top, int right, int bottom) = InkBounds(target.GetPixelBytes(), width, height);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(right - left + 1, Is.EqualTo(200).Within(3), "the cue is half the canvas's width");
                Assert.That(bottom - top + 1, Is.EqualTo(113).Within(3), "and half its height — not half the picture's, which would be 134");
                Assert.That(bottom, Is.EqualTo(height - 1).Within(2), "the canvas sits on the surface's bottom edge");
            }
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>
    /// Two events can be up at the same time — the Matrix's title arrives as one SRT event per character — and they share an
    /// alignment band, so each has to make room for the one before it rather than being drawn on the same spot.
    /// </summary>
    [Test]
    public void StacksSimultaneousCuesInsteadOfDrawingThemOnOneAnother()
    {
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 480;
            const int height = 200;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            using SubtitleCue first = Cue("0,Default,,0,0,0,,帝");
            using SubtitleCue second = Cue("0,Default,,0,0,0,,帝国黑客帝国黑客");

            using (CanvasDrawingSession session = target.CreateDrawingSession())
            {
                session.Clear(default(Color));
                DrawCues(session, device, (List<SubtitleCue>)[first, second], SubtitlePresentation.Identity, _emptyFonts, width, height);
            }

            byte[] pixels = target.GetPixelBytes();
            List<(int Top, int Bottom, int Left, int Right)> bands = InkBands(pixels, width, height);

            Assert.That(bands, Has.Count.EqualTo(2), "two cues, two separate bands of ink");

            // The bands are listed from the top of the surface down, so the last one is the cue drawn first: it keeps the
            // bottom, where its alignment asked for it, and the cue after it makes room above.
            (int Top, int Bottom, int Left, int Right) lowest = bands[^1];
            (int Top, int Bottom, int Left, int Right) highest = bands[0];
            Assert.That(highest.Bottom, Is.LessThan(lowest.Top), "the second cue sits above the first, with clear space between them");
            Assert.That(lowest.Right - lowest.Left, Is.LessThan(highest.Right - highest.Left), "the wide line is the one that went up");
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>
    /// Cues that the chrome moves go on stacking from where they ended up, not from where they would have gone: the gap the
    /// second cue makes is measured against the first one's final place, so a bar that lifts both does not fold them onto one
    /// another.
    /// </summary>
    [Test]
    public void StacksCuesThatTheSafeRegionMovesTogether()
    {
        CanvasRenderTarget? target = null;
        try
        {
            CanvasDevice device;
            try
            {
                device = EnsureDetachedDevice();
            }
            catch (Exception exception)
            {
                Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
                return;
            }

            const int width = 480;
            const int height = 200;
            target = new CanvasRenderTarget(device, width, height, 96.0f);

            using SubtitleCue first = Cue("0,Default,,0,0,0,,帝");
            using SubtitleCue second = Cue("0,Default,,0,0,0,,帝国黑客帝国黑客");

            // A bar along the bottom of the surface, so both cues have to leave the band they were laid out in.
            SubtitlePresentation presentation = SubtitlePresentation.Identity with
            {
                Insets = new SubtitleInsets(0.0, 0.0, 0.0, 100.0),
            };

            using (CanvasDrawingSession session = target.CreateDrawingSession())
            {
                session.Clear(default(Color));
                DrawCues(session, device, (List<SubtitleCue>)[first, second], presentation, _emptyFonts, width, height);
            }

            List<(int Top, int Bottom, int Left, int Right)> bands = InkBands(target.GetPixelBytes(), width, height);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(bands, Has.Count.EqualTo(2), "two cues, two separate bands of ink");
                Assert.That(bands[^1].Bottom, Is.LessThanOrEqualTo(height - 100), "the cue that kept the bottom is clear of the bar");
                Assert.That(bands[0].Bottom, Is.LessThan(bands[^1].Top), "and the one above it still sits above it");
            }
        }
        finally
        {
            target?.Dispose();
        }
    }

    /// <summary>
    /// The rows of the surface that hold ink, as one entry per run of them: what tells "stacked" from "drawn on top of each
    /// other" without knowing anything about fonts.
    /// </summary>
    private static List<(int Top, int Bottom, int Left, int Right)> InkBands(byte[] pixels, int width, int height)
    {
        List<(int Top, int Bottom, int Left, int Right)> bands = [];
        bool inBand = false;
        int top = 0;
        for (int y = 0; y < height; y++)
        {
            bool rowHasInk = false;
            for (int x = 0; x < width; x++)
            {
                if (AlphaAt(pixels, width, x, y) == 0)
                {
                    continue;
                }

                rowHasInk = true;
                break;
            }

            if (rowHasInk && !inBand)
            {
                inBand = true;
                top = y;
            }
            else if (!rowHasInk && inBand)
            {
                inBand = false;
                bands.Add((top, y - 1, LeftOf(pixels, width, top, y - 1), RightOf(pixels, width, top, y - 1)));
            }
        }

        if (inBand)
        {
            bands.Add((top, height - 1, LeftOf(pixels, width, top, height - 1), RightOf(pixels, width, top, height - 1)));
        }

        // Top of the surface first, so "above" is the earlier entry.
        return bands;
    }

    private static int LeftOf(byte[] pixels, int width, int top, int bottom)
    {
        for (int x = 0; x < width; x++)
        {
            for (int y = top; y <= bottom; y++)
            {
                if (AlphaAt(pixels, width, x, y) != 0)
                {
                    return x;
                }
            }
        }

        return width;
    }

    private static int RightOf(byte[] pixels, int width, int top, int bottom)
    {
        for (int x = width - 1; x >= 0; x--)
        {
            for (int y = top; y <= bottom; y++)
            {
                if (AlphaAt(pixels, width, x, y) != 0)
                {
                    return x;
                }
            }
        }

        return -1;
    }

    private static SubtitleCue Cue(string text)
    {
        return new SubtitleCue
        {
            Start = TimeSpan.Zero,
            End = TimeSpan.FromSeconds(2),
            Text = text,
        };
    }

    /// <summary>
    /// A new size is answered with a new chain, not a resized one. Something Win2D has drawn into cannot be resized: the
    /// wrapper around its back buffer is a WinRT object whose reference DXGI counts, and it lives until its finalizer runs,
    /// so <c>ResizeBuffers</c> fails with <c>DXGI_ERROR_INVALID_CALL</c> — and keeps failing — which is how a window that
    /// changed size came to lose its subtitles with a warning instead.
    /// </summary>
    [Test]
    public void ReplacesItsChainForANewSizeInsteadOfResizingIt()
    {
        RecordingTarget target = new(640, 360, 1.0);
        using Win2DSubtitleRenderer renderer = new();

        OperationResult configured = renderer.Configure(Setup(Stream(), [], target));
        if (!configured.IsSuccessful)
        {
            Assert.Ignore($"This machine has no usable graphics device: {configured.Message}");
            return;
        }

        using SubtitleCue cue = new()
        {
            Start = TimeSpan.Zero,
            End = TimeSpan.FromSeconds(2),
            Text = "0,Default,,0,0,0,,Growing",
        };

        OperationResult first = renderer.Show((List<SubtitleCue>)[cue], TimeSpan.Zero, SubtitlePresentation.Identity);
        Assert.That(first.IsSuccessful, Is.True, first.Message);
        nint firstChain = target.Attached;
        Assert.That(firstChain, Is.Not.Zero, "the host was handed a chain to compose");

        target.SetSize(800, 450);
        target.RaiseSizeChanged();

        OperationResult grown = renderer.Show((List<SubtitleCue>)[cue], TimeSpan.Zero, SubtitlePresentation.Identity);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(grown.IsSuccessful, Is.True, grown.Message);
            Assert.That(target.Attached, Is.Not.EqualTo(firstChain), "a size change is a new chain, not a resize of the old one");
        }

        target.SetSize(640, 360);
        target.RaiseSizeChanged();

        OperationResult shrunk = renderer.Show((List<SubtitleCue>)[cue], TimeSpan.Zero, SubtitlePresentation.Identity);
        Assert.That(shrunk.IsSuccessful, Is.True, shrunk.Message);
    }

    /// <summary>
    /// A cue carrying a small opaque image, positioned and sized as fractions of the canvas the decoder names — the
    /// picture's own box when it names none, which is the fallback these most of the drawing here is checked against.
    /// </summary>
    private static SubtitleCue BitmapCue(double left, double top, double imageWidth, double imageHeight, int canvasWidth = 0, int canvasHeight = 0)
    {
        return new SubtitleCue
        {
            Start = TimeSpan.Zero,
            End = TimeSpan.FromSeconds(2),
            Image = new SubtitleImage
            {
                Buffer = FakeImage.Create(4, 2),
                CanvasWidth = canvasWidth,
                CanvasHeight = canvasHeight,
                Left = left,
                Top = top,
                Width = imageWidth,
                Height = imageHeight,
            },
        };
    }

    /// <summary>The alpha of one pixel of a blue-green-red-alpha buffer.</summary>
    private static byte AlphaAt(byte[] pixels, int width, int x, int y)
    {
        return pixels[((y * width) + x) * 4 + 3];
    }

    /// <summary>The colour of the most opaque pixel of a blue-green-red-alpha buffer, which is the ink itself.</summary>
    private static Color InkColour(byte[] pixels)
    {
        int best = 0;
        for (int index = 4; index < pixels.Length; index += 4)
        {
            if (pixels[index + 3] > pixels[best + 3])
            {
                best = index;
            }
        }

        return Color.FromArgb(pixels[best + 3], pixels[best + 2], pixels[best + 1], pixels[best]);
    }

    /// <summary>The alpha of the most opaque pixel of a blue-green-red-alpha buffer, which is the ink at its strongest.</summary>
    private static int InkAlpha(byte[] pixels)
    {
        int alpha = 0;
        for (int index = 3; index < pixels.Length; index += 4)
        {
            alpha = Math.Max(alpha, pixels[index]);
        }

        return alpha;
    }

    /// <summary>An opaque white image in unmanaged memory, which is what a decoder hands over.</summary>
    private sealed class FakeImage : ISubtitleImageBuffer
    {
        private nint _pixels;

        private FakeImage(nint pixels, int width, int height)
        {
            _pixels = pixels;
            Width = width;
            Height = height;
        }

        public int Width { get; }

        public int Height { get; }

        public int Stride => Width * 4;

        public nint Pixels => _pixels;

        public long Length => Stride * Height;

        internal static FakeImage Create(int width, int height)
        {
            int stride = width * 4;
            nint pixels = Marshal.AllocHGlobal(stride * height);
            for (int index = 0; index < stride * height; index++)
            {
                Marshal.WriteByte(pixels, index, 0xFF);
            }

            return new FakeImage(pixels, width, height);
        }

        public void Dispose()
        {
            nint pixels = _pixels;
            if (pixels == 0)
            {
                return;
            }

            _pixels = 0;
            Marshal.FreeHGlobal(pixels);
        }
    }

    /// <summary>
    /// Drawing offscreen costs nothing: two checks that draw with the fixture's device leave the number of live Direct3D
    /// devices alone, because the drawing takes the device it is handed rather than making one.
    /// </summary>
    [Test]
    public void DrawsWithTheDeviceItIsHandedAndNoOther()
    {
        CanvasDevice device = EnsureDetachedDevice();
        int baseline = D3D11Device.AliveDeviceCount;

        int rows = InkRows(device, 480, 240, SubtitlePresentation.Identity);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows, Is.GreaterThan(0), "the drawing happened");
            Assert.That(D3D11Device.AliveDeviceCount, Is.EqualTo(baseline), "and it bought no device of its own");
        }
    }

    /// <summary>How many pixels carry anything at all, in the blue-green-red-alpha buffer the surface reads back as.</summary>
    private static int DrawnPixels(byte[] pixels)
    {
        int drawn = 0;
        for (int index = 0; index + 3 < pixels.Length; index += 4)
        {
            if (pixels[index] != 0 || pixels[index + 1] != 0 || pixels[index + 2] != 0 || pixels[index + 3] != 0)
            {
                drawn++;
            }
        }

        return drawn;
    }

    /// <summary>
    /// The device the offscreen checks draw with, which is the fixture's own: a composed swap chain cannot be read back, so
    /// these tests draw into a render target of their own and pass it the device to draw through.
    /// </summary>
    private static CanvasDevice EnsureDetachedDevice()
    {
        if (_detachedDevice is not null)
        {
            return _detachedDevice;
        }

        try
        {
            OperationResult<D3D11Device> created = D3D11Device.Create();
            Assert.That(created.IsSuccessful, Is.True, created.Message);
            _detachedDeviceOwner = created.Result;
            _detachedDevice = CanvasDevice.CreateFromDirect3D11Device(SubtitleCompositor.CreateWin2DDevice(created.Result));
            return _detachedDevice;
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            throw;
        }
    }

    [OneTimeTearDown]
    public void ReleaseDetachedDevice()
    {
        _detachedDevice?.Dispose();
        _detachedDevice = null;
        _detachedDeviceOwner?.Dispose();
        _detachedDeviceOwner = null;
    }

    private static CanvasDevice EnsureCanvasDevice(Win2DSubtitleLayer drawing)
    {
        try
        {
            return drawing.CanvasDevice;
        }
        catch (InvalidOperationException exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            throw;
        }
    }

    private static SubtitleStreamInfo Stream()
    {
        return new SubtitleStreamInfo { Index = 2, CodecId = "subrip" };
    }

    /// <summary>
    /// The safe region is not the box the words are laid out in, it is what they must stay inside: a cue the chrome does not
    /// reach is left exactly where the picture puts it. Laying it out against the safe region instead would move every cue the
    /// moment any chrome appeared — the middle band would follow the bar up by half its height, and a bottom band the bar
    /// already clears would still be pushed by the whole of it.
    /// </summary>
    [Test]
    public void LeavesTheWordsWhereTheyAreWhenTheSafeRegionAlreadyHoldsThem()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 300;

        // Bottom-anchored words, with a strip shorter than the margin they already keep: nothing about them is covered.
        byte[] bare = RenderInk(device, width, height, SubtitlePresentation.Identity);
        byte[] shortStrip = RenderInk(device, width, height, SubtitlePresentation.Identity with
        {
            Insets = new SubtitleInsets(0.0, 0.0, 0.0, 2.0),
        });

        // Middle-anchored words and a bar along the bottom of the surface: the bar is nowhere near the middle.
        byte[] middle = RenderInk(device, width, height, SubtitlePresentation.Identity, "0,Default,,0,0,0,,{\\an5}Visible words");
        byte[] middleWithBar = RenderInk(device, width, height, SubtitlePresentation.Identity with
        {
            Insets = new SubtitleInsets(0.0, 0.0, 0.0, 100.0),
        }, "0,Default,,0,0,0,,{\\an5}Visible words");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(DrawnPixels(bare), Is.GreaterThan(0), "the cue is drawn for this to say anything");
            Assert.That(shortStrip, Is.EqualTo(bare), "a strip the words already clear must not move them at all");
            Assert.That(DrawnPixels(middle), Is.GreaterThan(0), "the middle cue is drawn too");
            Assert.That(middleWithBar, Is.EqualTo(middle), "and a bar below it must not move it either");
        }
    }

    /// <summary>
    /// What the safe region costs is the least that puts the words inside it, not a fixed offset of its own size: a bottom
    /// band under a bar moves up by the bar, less the margin it already kept from the edge, so it ends flush with the bar
    /// rather than a margin above it — and a bar twice as tall moves it by twice as much.
    /// </summary>
    [Test]
    public void MovesTheWordsOnlyAsFarAsTheSafeRegionNeeds()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 300;
        // The margin a cue keeps from the edge of the surface, which is already clear of the chrome.
        double margin = height * 0.03;

        byte[] bare = RenderInk(device, width, height, SubtitlePresentation.Identity);
        byte[] shortBar = RenderInk(device, width, height, SubtitlePresentation.Identity with
        {
            Insets = new SubtitleInsets(0.0, 0.0, 0.0, 60.0),
        });
        byte[] tallBar = RenderInk(device, width, height, SubtitlePresentation.Identity with
        {
            Insets = new SubtitleInsets(0.0, 0.0, 0.0, 120.0),
        });

        (int _, int bareTop, int _, int bareBottom) = InkBounds(bare, width, height);
        (int _, int shortTop, int _, int shortBottom) = InkBounds(shortBar, width, height);
        (int _, int tallTop, int _, int tallBottom) = InkBounds(tallBar, width, height);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shortBottom, Is.LessThanOrEqualTo(height - 60), "the words are clear of the bar");
            Assert.That(tallBottom, Is.LessThanOrEqualTo(height - 120), "and of the taller one");
            Assert.That(bareBottom - shortBottom, Is.EqualTo(60 - margin).Within(2.0),
                "the words moved by the bar less the margin they already kept");
            Assert.That(shortBottom - tallBottom, Is.EqualTo(60.0).Within(2.0),
                "so a bar twice as tall costs exactly its extra height");
            Assert.That(bareBottom - bareTop, Is.EqualTo(shortBottom - shortTop), "and they are the same size they were");
        }
    }

    /// <summary>
    /// A cue too wide for the safe region cannot be kept inside it, so the room is shared between its two sides: the words
    /// stay centred on the region the chrome leaves rather than pinned against its left edge. The clamp gave a run wider
    /// than the region no room to move at all, and the left edge it fell back on drew a centred line as a left-aligned one.
    /// </summary>
    [Test]
    public void CentresACueTooWideForTheSafeRegionInsteadOfPinningItToItsLeftEdge()
    {
        CanvasDevice device;
        try
        {
            device = EnsureDetachedDevice();
        }
        catch (Exception exception)
        {
            Assert.Ignore($"This machine has no usable graphics device: {exception.Message}");
            return;
        }

        const int width = 480;
        const int height = 300;

        byte[] bare = RenderInk(device, width, height, AtFixedSize(48.0));
        (int bareLeft, int bareTop, int bareRight, int bareBottom) = InkBounds(bare, width, height);
        int cueWidth = bareRight - bareLeft + 1;
        Assert.That(bareRight, Is.LessThan(width), "the cue is drawn whole inside the surface for this to say anything");

        // Chrome down both sides, leaving less room than the words take up.
        double strip = ((width - cueWidth) / 2.0) + 40.0;
        byte[] squeezed = RenderInk(device, width, height, AtFixedSize(48.0) with
        {
            Insets = new SubtitleInsets(strip, 0.0, strip, 0.0),
        });
        (int squeezedLeft, int squeezedTop, int squeezedRight, int squeezedBottom) = InkBounds(squeezed, width, height);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(squeezedLeft, Is.LessThan((int)strip), "the words reach into the chrome on their left, not only on their right");
            Assert.That(squeezedLeft, Is.EqualTo(bareLeft).Within(2), "so they stay where they were, centred on the region");
            Assert.That(squeezedRight, Is.EqualTo(bareRight).Within(2));
            Assert.That(squeezedBottom - squeezedTop, Is.EqualTo(bareBottom - bareTop).Within(2), "and they are not resized");
        }
    }

    /// <summary>
    /// Stands in for the host's panel: it records the swap chain it was handed and reports the size the renderer asks
    /// for, which is all a renderer needs from a surface to be exercised without a window.
    /// </summary>
    private sealed class RecordingTarget(int width, int height, double scale) : IVideoRenderTarget
    {
        private int _width = width;
        private int _height = height;

        public int SurfaceWidth => _width;

        public int SurfaceHeight => _height;

        public double RasterizationScale => scale;

        public nint Attached { get; private set; }

        public event Action? SurfaceSizeChanged;

        public void AttachPresentationSurface(nint swapChain)
        {
            Attached = swapChain;
        }

        public void SetSize(int newWidth, int newHeight)
        {
            _width = newWidth;
            _height = newHeight;
        }

        public void RaiseSizeChanged()
        {
            SurfaceSizeChanged?.Invoke();
        }
    }
}
