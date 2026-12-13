# Rendering interpretation audit — 2026-12-09

This pass covers material blending and opacity, texture row orientation, and WDB
sprite orientation. It is a bounded rendering review, not a claim that the editor
reproduces every native renderer or gameplay behavior.

## Source evidence

Reviewed the local `D:/Code/LR1/decomp_racers` checkout at `1224b82c` against its
configured GOLDP comparison build. `reccmp-reccmp --target GOLDP --verbose <address>`
reported 100% matches for the following routines. Unrelated ambiguous global-symbol
warnings in reccmp do not change these function results.

| Routine | Address | Applied interpretation |
|---|---|---|
| `GolMaterialLibrary::Load` | `0x10026270` | Blend factors and constant transparency are distinct material settings. |
| `GolD3DRenderDevice::ApplyMaterialHw` | `0x1000a2c0` | Explicit blend factors use vertex/texture alpha; constant material opacity replaces vertex alpha. |
| `GolTextureList::Load` | `0x1002b5a0` | TDB vertical flipping is optional and must be honored per texture. |
| `GolTransform::GetDirectionUp` | `0x100029d0` | Camera direction and up are distinct basis vectors. |
| `GolBillboard::BuildModelMatrix` | `0x10014e50` | Axis-locked and free sprites use different bases; retain native axis scale and signed dimensions. |
| `GolBillboard::DrawQuad` | `0x10014ff0` | Native quad corners have fixed UV assignments. |

LibLR1 already represents the native blend enums, transparency tokens, texture flip
flag and sprite fields. These fixes consume those definitions without adding a
second native parser or changing game files.

## Corrected interpretations

- RACEC2R0 `ktltbm` and `ktcldstm` specify source-alpha/inverse-source-alpha blending.
  `KTLTBM.GDB` stores opacity values 0 and 128 in vertex colors. Loading material
  opacity alone misses this fade, and disabling vertex colors previously removed
  the opacity channel along with RGB tinting.
- The runtime loader supplies straight RGB, not premultiplied RGB. The renderer now
  uses the material's native blend factors and compensates the built-in effect's
  constant-alpha multiplication once. This prevents opaque-looking rays and
  double-darkened constant-opacity surfaces. Color-keyed pixels retain their RGB
  while alpha is zero, allowing an opaque inspection view.
- Vertex tint and opacity are independent. GPU buffer variants preserve only the
  channels required by the selected material and display controls. Native materials
  without explicit blending ignore unused vertex alpha. Buffer variants are created
  lazily on the render thread and disposed with the source model.
- RACEC2R0 `skullhd` and `skullhd2` have no TDB flip flag, while the ray textures do.
  The previous loader flipped every texture. Both native BMP and replacement-image
  paths now honor the per-texture flag, including animation texture overrides.
- Sprite quad construction follows the matched basis: free sprites use negative
  camera up; locked sprites use their supplied axis and project the facing normal
  off that axis. Texture-corner labels do not necessarily identify screen corners.
- Follow-up on 2026-12-13: RACEC2R1 `PSBRIDGE` uses a binary texture color key
  without native blending or constant opacity. Deferring it with depth writes
  disabled allowed later, farther triangles in the same part to overwrite nearer
  faces. Binary cutout meshes and sprites now retain depth writes for surviving
  texels; holes are still discarded. Fractional replacement-image alpha, constant
  opacity, vertex fades and explicit native blends retain the translucent pass.

The new Texture Transparency setting affects texture, material and vertex opacity,
is independent of Vertex Colors, and is persisted. Disabling it uses opaque color
output and disables alpha rejection while retaining depth occlusion.

## Verification

- Explicit desktop and headless project builds.
- `Desktop.exe --material-projection-only <GAMEDATA>` audits 1,705 native materials,
  including 25 blend settings and 104 constant-opacity settings. No surveyed material
  combines competing opacity tokens or an opacity token with a blend block; ordered
  interpretation must be revisited if such input is encountered.
- `Desktop.exe --transparency-rendering-only [artifact-directory]` checks actual
  framebuffer pixels for straight-alpha layering, native ray opacity with tinting
  disabled, opaque native materials, constant opacity, additive blending, the new
  display toggle, cutouts, sprite/mesh ordering and depth restoration. A PSBRIDGE
  fixture emits overlapping near/far faces in one part using its real loaded material;
  a fractional replacement-image fixture confirms blending is retained. It also loads
  the real skull texture onto the GPU and verifies its rows and color key.
- The headless `--billboards-only <GAMEDATA>` checks 135 assembled sprites across
  13 courses, including native free/locked corner fixtures and material animation.
- The desktop regression harness checks menu/checkbox synchronization without
  starting an editor window.

Full-course visual acceptance in the editor and in-game comparison remain separate
from these automated checks. The previously observed full headless-suite fly-in
camera assertion is outside this rendering pass.

## Remaining fidelity limits

This pass does not reproduce native lighting, flat/Gouraud shading, every
decal/modulation path, texture filtering/wrapping policy, or the unnamed texture
flags. Native alpha-test comparison blocks remain parsed and preserved; the desktop
currently uses its existing zero-alpha cutout test. General intersecting translucent
triangles still use part-level sorting rather than order-independent transparency.
These limits should remain explicit in future renderer reconciliation work.
