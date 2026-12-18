# Ultra HD character pictures (plan, 2026-12-15)

Author's ask: start on ultra HD character pictures. Not the standard option for now: an opt-in
style next to No background, which stays the default.

## Where we are

- The No background picture ("clearhd", and "clear", which is now the same size) is the
  character drawn twice as a 3D model, on black and on white, at the screen's edge for a
  couple of frames, and the app lifts the character out (`GridDecoder.ClearPortrait`).
- Its square is exactly the Framing preview's size: 166 UI units at the preview's effective scale
  (`ns.clearSize()`, about 230 px at 1440p, 175 px at 1080p). A bigger model frame with the same
  camera showed a wider view, which is why it is tied to the preview.
- The check-in's crop carries the square's size in pixels (`"0,0,1000,<px>"`), and the app already
  takes any size from 32 to 1024 (`GridDecoder.BoxSize`). So the app side mostly works already.

## The idea

Keep the model frame 166 units (same framing as the preview) and only raise its scale: a model's
own units stay the same while each unit covers more pixels. Model scale = `size / 166`, relative to
the box (whose units are screen pixels), which is the same formula as today at `size = clearSize()`.

Ultra HD size = twice the preview's pixels and at least 512 px, but at most what fits: two squares
stacked plus padding within 90% of the screen's height (480 px at 1080p, 622 at 1440p, 934 at 4K),
at most 1000 (what the app reads), and never smaller than No background.

Risk: our own camera (`learnCamera`/`ownCamera`) is read per look and tag on a loaded model. Whether
its numbers hold at another scale is unknown, so the Ultra HD models get their own tag ("uhd") and
learn their own camera at their own scale. If the framing then still differs from the preview, the
fallback is to learn the camera on a "picture"-tagged model and only scale the frame.

## Round 2 (2026-12-18, author: "looks good, can we go even higher?")

Stacked squares capped Ultra HD at about 480 px on a 1080p screen. Now its two squares sit side by
side (black left, white right; crop ",w"), so each can be as big as fits in 90% of the screen's
height and, both together, 90% of its width: 858 px at 1080p, 1146 at 1440p, 1722 at 4K (16:9).
While loading, the wide box waits below the screen with both models' top pixel row on it (an edge
column would leave the inner model fully off screen, and an off-screen model's camera doesn't
settle). That's the most one screenshot can give; beyond it would need two shots per picture or a
bigger screen. Trade-off: the flash at the shot now covers most of the screen for a few frames.

Author then asked for both (2026-12-18): **Ultra HD** ("uhd") is round 1 again (stacked, twice the
preview's pixels, small flash) and **Max HD** ("maxhd") is the side-by-side, screen-sized one. Each
size learns its own camera (tag "hd<size>").

## Steps

1. **Ultra HD style, opt-in (this PR).**
   - Addon (`LiveGrid.lua`): style "uhd" in `CLEAR_SIZES`; `ns.pictureSize(style)` (preview size for
     No background, 512 px capped to the screen for Ultra HD); `layoutClear` sets model scale
     `size / PREVIEW_MODEL` and the "uhd" camera tag; the crop sends the real size.
   - Addon (`PortraitChoice.lua`): "Ultra HD (test)" in the Picture tab's Style list only, not in the
     login box; Framing/tips treat it like No background (`ns.isClearStyle`).
   - App: "uhd" in `FlavorSettings.PortraitStyles`, `Entry.CarriesPicture`, `CharacterArt`
     see-through checks; a "Ultra HD (test)" choice in Sharing > Your picture. Default unchanged.
   - Tests for the size math, the crop, the style list and the settings round trip.
2. **In-game test on the author's PC** (test build): framing equals the preview? flash acceptable at
   that size? file sizes, time to shot. Try 1080p and 1440p if possible. Debug with
   `/wct picture debug`.
3. **App display.** Where does a bigger picture show? Home card and character card already scale
   down; add a click-to-enlarge view of the character picture (and on the Characters tab), so Ultra
   HD is visible. Discord thumbnails stay 80x80 (Discord's limit); maybe use the picture as the
   post's image only when there is no event screenshot (ask the author).
4. **Addon TGA.** The addon's slot TGA (64x64) stays; nothing to do unless the author wants a bigger
   in-addon picture.
5. **Make it standard?** Only after the author has used it for a while: then fold "clear" into
   "clearhd" and decide whether Ultra HD replaces it.

## Open questions for the author

- Is twice the preview enough? At 1080p the screen height caps it at 480 px; side by side instead
  of stacked would allow more there.
- Is the bigger flash at login OK for an opt-in?
