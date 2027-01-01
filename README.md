# Celeste for the MiSTer

Maddy Makes Games' platformer of 2018 on a MiSTer (DE10-Nano): the game's own Linux build (C# on FNA) running on Mono
6.12, drawn by [Pinedra GPU](https://github.com/catallo/pinedra-gpu)'s core with the OpenGL ES 2 profile.

**The game is not included.** You need your own copy, itch.io's Linux download (DRM-free): `Celeste.exe` (2,572,800
bytes), `FNA.dll` and `Content/`. Steam's Linux build doesn't work: it ends at its start without the Steam client.

This repository has the port's sources and releases its built program. It is made to be installed by
[Pinedra Collection](https://github.com/pinedra-collection/collection), whose folder `ports/celeste` names one release of
this repository by its checksum and has the scripts that start the game (`run.sh`) and make its files once
(`prepare.sh`). A release alone does not run without them, the core and its driver.

This is a non-commercial fan project, not affiliated with or endorsed by Maddy Makes Games. Audio engine: FMOD Studio by
Firelight Technologies Pty Ltd.

## Frame times

- **Frame times** on a MiSTer at 320 x 240 (ES2 driver of pinedra-gpu's main at 7631283): 10/j-19
  15.5 ms, 6/00 13.0 ms (60 frames a second in the levels); title 42 ms, chapter select 46 ms. The
  menus' 3D mountain is the GPU's limit there (about 27 ms of its time a frame alone).

## What the port changes

| Part | Change |
|---|---|
| `src/CelestePatches.cs` | JohnnyonFlame's fnapatches (MIT, `src/LICENSE.fnapatches`): the graphics presets, loaded through Harmony |
| `src/Fast.cs`, `src/Fast2.cs` | Pinedra's: the levels' entities, tiles and backgrounds drawn with fewer draws and less overdraw; culling that keeps the picture the same |
| `src/Mtn.cs` | The overworld's models drawn indexed and culled by mesh (pixel-identical); the buildings (33,418 triangles) from a coarse copy, vertices merged on a 0.03 grid where their texture coordinates agree (20,307 triangles; chapter select 69 to 46 ms). `CEL_MTNLOD=0` draws them in full |
| `src/Trail.cs` | The trails (TrailManager), above all those of the chasers in Old Site (each leaves a copy every 0.1 s that lasts a second): each copy drawn only where its 64 x 64 cell has something, the target whitened only where it was drawn into. The cells hold what the game's own pass leaves (`CEL_TRAILCHECK=1` reads the target back and checks); the smaller quads sample the same texels, but where a copy sits exactly half a pixel off the GPU's rounding may pick a neighbouring one. 2/10, five chasers: about 0.8 ms a frame |
| `src/Chase.cs` | The chasers find the player's state of a moment ago by halving instead of walking 4 s of states from the oldest (0.8 ms a frame with five); the same state (`CEL_CHASECHECK=1` asks the game's walk too and counts differences) |
| `src/Dust.cs` | The dust creatures of the Celestial Resort (up to 250 in a room of Mr. Oshiro's chase). A creature coming into view asks only the spinners near it whether they are beside its spikes, not every spinner in the room (2 to 3 ms each, up to 25 a frame); the same answer. Their sprites, drawn twice a frame (into the buffer their outlines are made from and into the level's picture), are drawn once into a target of their own, which both get; where spikes drawn among them reach them on both sides, or fewer than 16 are in sight, one by one. `CEL_DUSTCHECK=1` compares answers, sprites, the outlines' alpha and the pictures with the game's own. Roof 2 (163 creatures), 20 s: frames over 20 ms 173, now 8. Whether a creature is in view (asked three to four times a frame each, four points through the camera's matrix every time) from the camera's edges, worked out once until it moves, and one that stands still updated without what could change nothing (part 8 of `CEL_FAST2`; 1.2 million answers compared, 0 wrong): 7A d-11 18.6 to 15.0 ms of the game's thread a frame |
| `src/Tent.cs` | Reflection's tentacles (four layers an entity, eleven quads a tentacle), whose vertices the game wrote in every update and drew whole, on screen or not: written when drawn, only the quads that reach the view, with the texture coordinates worked out once; two layers the level draws one after the other in one draw. `CEL_TENTCHECK=1` compares every vertex with the game's own and the quads left out with the view. Chapter 6's boss fight: 6A boss-04 24.0 to 16.7 ms a frame; of its 21 rooms 10 at 16.7 ms, the rest 17 to 21. Where the tentacles are, with what a layer's have in common worked out once (part 16 of `CEL_FAST2`), their arms' sines from a table (32): their update 1.2 to 0.3 ms in 6B b-01. Their quads (64) and the water's (128) go into the level's batch of sprites, in their place in its order, instead of ending it for a draw of their own: 1 to 2.8 ms of the game's thread a frame in 6A, about 1 in 6B; the check draws both ways (1 of 18.4 million pixels differs, by 1 of 255) |
| `src/Wipe.cs` | Farewell's screen wipe (StarfieldWipe, each death there): the game drew its 64 stars into a 1922 x 1082 target every frame and shrank it onto the 320 x 180 view; here into one twice the view's size (`CEL_WIPEK`, 0 for the game's own), shown a pixel up and left as the game's. Not the same pixels: 0.94 % of them differ during a wipe, on the stars' edges (`CEL_WIPECHECK=1` counts them against the game's and writes pictures). Farewell a-02, a death every 4 s: the wipes took 2743 ms a death, 431 of 455 frames over 20 ms; now 1097 ms, 11 of 650 (65 frames, 1083 ms at 60 a second). Part 1073741824 of `CEL_FAST` |
| `src/Lava.cs` | Core's lava (LavaRect: FireBarrier, RisingLava, SandwichLava), whose whole outline the game wrote in every frame it moved (three quads every 4 pixels of each edge, two sines each) and drew, on screen or not, with every bubble: written when drawn, only the steps and quads that reach the view, from the lava as the game last wrote it (RisingLava changes its colours when it stops); bubbles outside the view left out. Exact (`CEL_LAVACHECK=1`: 0 of 9.2 million vertices differ, no quad left out reaches the view, the camera toured over 9B c-04 and c-06; with the camera over the whole room c-01, c-03 and c-04 16.7 to 16.8 ms a frame). 9B c-04 31.4 to 16.7 ms a frame (11,500 triangles a frame before), c-03 19.3 to 16.7, c-01 38 to 15 frames over 20 ms in 20 s. Part int.MinValue (bit 31) of `CEL_FAST` |
| `src/Bord.cs` | The crystal spinners' black outlines (CrystalStaticSpinner.Border: each spinner's sprites four times in black, a pixel to each side; 6B b-01 1,525 sprites a frame, and most of the 4 ms the level then took to hand its sprites to the driver, which the profile counted as the water's): drawn into a target the size of the room as each spinner comes into view, and the part in view drawn once in place of the first outline; an outline whose spinner went out of view is cleared, with the visible ones it touches drawn again, when it would show. Spinners attached to something drawn as before; one by one in a transition or when anything else is drawn among them. The same pixels (`CEL_BORDCHECK=1`: 0 of 11.4 million differ, the camera toured over 6B b-01 and b-06). 6B b-01 to b-08 and b-10, 15 s each: 21.9-30.6 ms a frame before, 16.7-19.2 now. Part 1 of `CEL_FAST2` (`CEL_FAST` has no bits left) |
| `src/Idle.cs` | Rooms with hundreds of things far from the view, above all Farewell's (j-16: 299 lightnings, 150 pieces of debris): lightnings, floating debris and floating blocks out of view updated only as far as it can change anything (part 2 of `CEL_FAST2`), only the lightnings' edges near the view made and drawn (4), their lines in the level's batch of sprites (256). `CEL_FASTCHECK=1` does the game's own beside it: 0 of 1.05 million comparisons differ. j-16: mean frame 21.7 to 18.5 ms |
| `src/Irq.cs` | The CPUs by the scene. In the levels, where the game's thread (CPU0) limits the frame, the USB controller's interrupt (dwc2, ~9,000 a second) and every other program (`PND_CPU_ISOLATE=1`, as Maldita Castilla's launcher does) go to CPU1: 10/j-19 21.0 to 15.5 ms together. In the menus, where the driver's thread (CPU1) limits it, they go back. `run.sh` notes the masks and puts them back when the game ends. `PND_USB_IRQ=0`, `PND_CPU_ISOLATE=0` leave them. Also in the levels (`PND_OFF_CPU0`, a sum, 3 by default, 0 leaves both): 1 the thread that saves the game at a checkpoint (not the saves the game waits for: a chapter left, the options closed, the menus), 2 FMOD's own threads, which work in bursts of 14 to 20 ms at a real-time priority, to CPU1; not FMOD's in chapter 6, where some rooms got worse. Farewell j-16, frames over 20 ms in play: 12-13 to 1.4-3.3 %. And the code of a start's first save runs once before, into memory only, while the first level loads (`CEL_SAVE_FIRST=0`: not): the game's longest stop at that save 586-813 to 99-129 ms, the save itself 2.0-2.5 to 0.3-0.5 s |
| `src/Pace.cs` | One update and one picture per refresh, on the core's own refresh counter instead of FNA's clock (1/60 s steps in a level; elsewhere a step per refresh gone by, at most four), and the core's "in order" flag, which no SDL game had (the game's own vertical sync is off): a picture finished before the screen took the one before waits instead of replacing it. Chase room 2/10, 20 s, counted from the framebuffers the screen took: 137 refreshes repeating the picture before and 123 pictures never shown, then 6 and 8 (with the driver's thread at nice -20, `run.sh`). `PND_PACE=0`: FNA's own step |
| `src/Gc.cs` | The game's full garbage collection at every room transition and respawn (`Level.TransitionRoutine`, `Level.Reload`) only the nursery's: on the MiSTer, with a heap of ~115 MB, each full one was a frame of 175 to 265 ms; chapter 2's chase, rooms 3 to 2: transitions 19 to 69 ms, no major collection in 190 s. `PND_GC_FULL=1`: the game's own |
| `src/PndCeleste.cs` | The agent (`mono --agent`) that loads CelestePatches and removes the overlay's full-size buffer. Harmony's first use (2 s) while the game's thread starts the game, the patches of what the intro doesn't run and all compiling on the agent's thread, only the jumps on the game's: the intro stood still for 5 s, and the loading with it |
| `src/splash.c` | The game's own picture (`Graphics/SplashScreen.png`) on the screen while Mono starts, from `run.sh`: a core just loaded is black until a frame is finished |
| `src/Textures.cs`, `src/pndtex.h`, `src/celtex.c` | The game unpacked all its textures, 1 GB of pixels, before its first picture. Now a texture gets its pixels at its first use (FNA3D's patch), from one file that `celtex` makes at the install (`prepare.sh`): halved already, LZ4 in bands of at most 1 MB, the intro's and the menus' first (`celtex check CONTENT FILE` compares all with the game's own files: 1065 textures, 0 differ). The menus' are loaded in the spare time at the end of the intro. `CEL_LAZY=0`: as the game does it; `CEL_TEXTURES=`: without the file; `CEL_TEXLOG=1` each load's times |
| `src/Loading.cs` | The maps and the overworld's models read by pointer instead of a BinaryReader call a number: the same objects (all 27 maps, 121,553 elements, and 5 models, 143,742 vertices, compared). The maps wait until CelestePatches is ready, so that the menus never start without it. `CEL_LOADING=0`: the game's own |
| `fna3d-celeste.patch` | FNA3D 21.03 without Vulkan; the game's effects from `shaders/` (our GLSL, `CEL_SHADERS`) in place of MojoShader's translation |
| `fmod_sdl-rate.patch` | FMOD_SDL: FMOD mixes at `PND_FMOD_RATE` (24000; 0: FMOD's 48000), which takes a fifth of a core less |
| `src/fsbfad.c` | The banks' converter (`prepare.sh`) |
| `src/celfont.c` | The text's larger face (`prepare.sh`): Renogare's 192 face out of the GUI atlas, each glyph resampled (Lanczos) to the size, its metrics and kerning scaled |
| `build.sh`: `mono/etc/mono/config` | Mono finds the game's libraries (SDL2, FNA3D, FAudio, FMOD) by its own configuration too, not only by `FNA.dll.config` and `Celeste.exe.config` beside the game's files: `Celeste.exe`, `FNA.dll` and `Content/` alone are enough |
| `src/gssapi_stub.c` | `libgssapi_krb5.so.2`, which Mono's `libmono-native.so` needs and the MiSTer has not |

Diagnostics (environment): `CEL_PLAIN=1` the game's own drawing, `CEL_FAST=N` and `CEL_FAST2=N` masks of Fast's parts
(-1, the default, all; `CEL_FAST2=1 PND_OFF_CPU0=0`: as in 0.2.1),
`CEL_PATCH=0` no CelestePatches, `CEL_COST=1` the entities' costs in the log (`CEL_COSTSTEPS="Type.Method ..."`: more of
the game's methods timed; `CEL_COSTFRAME=N`: what took the time in each frame whose update took more than N ms).

## Building

It compiles against the game's own assemblies and needs FMOD's SDK (fmod.com, with a login), so no CI builds it. With
Docker, git and curl:

```sh
CELESTE_DIR=.../Celeste FMOD_SDK=.../fmodstudioapi11014linux.tar.gz ./build.sh WORKDIR
```

`WORKDIR/celeste-mister-VERSION.tar.gz` is the release. `build.sh` lists every pin, and stops when a file of the game's
is in the package. A published release stays as it is: a fix is a new version.

## Licences

The game is Maddy Makes Games'; nothing of it is in this repository or its releases. The code here is under the Mozilla
Public License 2.0 (`LICENSE`), but for `src/CelestePatches.cs`, which is JohnnyonFlame's fnapatches with changes (MIT,
`src/LICENSE.fnapatches`). The patches are under the licences of what they change.

A release also has, each with its licence in `LICENSES/`: Mono (MIT and others), FNA3D, MojoShader, FAudio and FMOD_SDL
(zlib), LZ4 (BSD), an ahead-of-time image of FNA (Ms-PL), Harmony (MIT), and the FMOD Studio 1.10.14 libraries
(`libfmod.so.10`, `libfmodstudio.so.10`). **FMOD is not free software**: its licence allows them here for non-commercial
use only, as a part of this port.
