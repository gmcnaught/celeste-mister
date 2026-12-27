/* pndtex.h: the game's textures (Content/Graphics/.../NAME.data) as our FNA3D keeps them, from a cache (textures.pnd,
 * written once by celtex, prepare.sh) or from the .data file itself. Shared by celtex.c and FNA3D.c.
 *
 * A .data file: width, height (int32), a flag "has alpha", then runs: length, and with alpha A B G R (A alone when it
 * is 0), without it B G R. Kept halved or quartered (PT_Quarter's rule), but for Gameplay and the effects' tables.
 * The cache: "PNDTEX3\0", the number of entries, 0; the entries sorted by hash; each picture's pixels (RGBA, the kept size)
 * in bands of PT_Rows rows, at most 1 MB, each its size (uint32) and an LZ4 block: Gameplay's 64 MB are never in memory at once. */
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

typedef struct { uint64_t hash; uint32_t at, size; uint16_t w, h, kw, kh; uint32_t source, rank; } PT_Entry;       /* 32 bytes */
/* rank: what needs it (celtex, Rank): the intro (to PT_INTRO), the menus (to PT_MENUS), the rest. The file has them in this order */
#define PT_INTRO 1
#define PT_MENUS 6
#define PT_MAGIC "PNDTEX3"

static uint64_t PT_Hash(const char *s) { uint64_t h = 1469598103934665603ull; for (; *s; s += 1) h = (h ^ (uint8_t) (*s == '\\' ? '/' : *s)) * 1099511628211ull; return h; }

/* 0: as it is, 1: half the size, 2: a quarter. whole: the Gameplay atlas */
static int PT_Quarter(int32_t w, int32_t h, int whole)
{
	if ((w == 256 && h == 256) || (w == 128 && h == 72) || (w == 320 && h == 180) || (w == 500 && h == 280)) return 0; /* tables, noise and pictures of effects: 4 MB in all */
	if (w == 4096 && h == 4096 && whole) return 0;
	return h >= 32 && (int64_t) w * h >= 4096 ? ((int64_t) w * h >= 3000000 ? 2 : 1) : 0;
}
#define PT_KEPT(v, q) ((q) == 2 ? (((v) + 1) / 2 + 1) / 2 : (q) ? ((v) + 1) / 2 : (v))

static int PT_Rows(int kw) { int r = (1 << 20) / (kw * 4); return r < 1 ? 1 : r; }

static void HDown(const uint8_t *s, uint8_t *d, int w, int h)
{
	int x, y, c, W = (w + 1) / 2, H = (h + 1) / 2;
	for (y = 0; y < H; y += 1) {
		const uint8_t *a = s + (size_t) 2 * y * w * 4, *b = (2 * y + 1 < h) ? a + w * 4 : a;
		for (x = 0; x < W; x += 1, d += 4) {
			int o = (2 * x + 1 < w) ? 4 : 0;
			for (c = 0; c < 4; c += 1) d[c] = (a[8 * x + c] + a[8 * x + o + c] + b[8 * x + c] + b[8 * x + o + c] + 2) >> 2;
		}
	}
}

/* n bytes at d the same as those o before them */
static void PT_Repeat(uint8_t *d, size_t o, size_t n)
{
	const uint8_t *s = d - o;
	while (n > o) { memcpy(d, s, o); d += o; n -= o; o *= 2; }
	memcpy(d, s, n);
}

static uint8_t *PT_File(const char *path, size_t *size)
{
	FILE *f = fopen(path, "rb"); long n; uint8_t *b;
	if (!f) return NULL;
	fseek(f, 0, SEEK_END); n = ftell(f); rewind(f);
	b = n > 0 ? malloc(n) : NULL;
	if (b && fread(b, 1, n, f) != (size_t) n) { free(b); b = NULL; }
	fclose(f); *size = b ? n : 0; return b;
}

/* a .data file's pixels at the kept size; NULL if it is not one. whole: Gameplay; no: never halved */
static uint8_t *PT_Decode(const char *path, int whole, int no, int32_t *kw, int32_t *kh)
{
	size_t n, total, at = 0; uint8_t *f = PT_File(path, &n), *d = NULL; const uint8_t *p, *e; int32_t w, h; int alpha, q;
	if (!f || n < 10) goto bad;
	memcpy(&w, f, 4); memcpy(&h, f + 4, 4); alpha = f[8] == 1; p = f + 9; e = f + n;
	if (w < 1 || h < 1 || w > 8192 || h > 8192) goto bad;
	total = (size_t) w * h * 4; d = malloc(total); if (!d) goto bad;
	while (at < total) {
		size_t run; uint32_t c;
		if (e - p < 2) goto bad;
		run = p[0] * 4u;
		if (alpha && p[1] == 0) { c = 0; p += 2; }
		else if (alpha) { if (e - p < 5) goto bad; c = p[4] | p[3] << 8 | p[2] << 16 | (uint32_t) p[1] << 24; p += 5; }
		else { if (e - p < 4) goto bad; c = p[3] | p[2] << 8 | p[1] << 16 | 0xFF000000u; p += 4; }
		if (run == 0 || run > total - at) goto bad;
		{ uint32_t *o = (uint32_t *) (d + at), *s = (uint32_t *) (d + at + run); while (o < s) *o++ = c; }
		at += run;
	}
	free(f); q = no ? 0 : PT_Quarter(w, h, whole);
	if (q) { HDown(d, d, w, h); if (q == 2) HDown(d, d, (w + 1) / 2, (h + 1) / 2); }
	*kw = PT_KEPT(w, q); *kh = PT_KEPT(h, q);
	return d;
bad:
	free(f); free(d); return NULL;
}

/* an LZ4 block of n bytes into exactly size bytes; 0 if it is damaged */
static int PT_Unpack(const uint8_t *s, size_t n, uint8_t *d, size_t size)
{
	const uint8_t *e = s + n; uint8_t *o = d, *oe = d + size;
	for (;;) {
		size_t l, m, off; uint8_t t, b;
		if (s >= e) return 0;
		t = *s++; l = t >> 4;
		if (l == 15) do { if (s >= e) return 0; b = *s++; l += b; } while (b == 255);
		if (l > (size_t) (e - s) || l > (size_t) (oe - o)) return 0;
		if (l <= 16 && e - s >= 16 && oe - o >= 16) memcpy(o, s, 16); else memcpy(o, s, l);
		o += l; s += l;
		if (s == e) return o == oe;
		if (e - s < 2) return 0;
		off = s[0] | s[1] << 8; s += 2; m = t & 15;
		if (m == 15) do { if (s >= e) return 0; b = *s++; m += b; } while (b == 255);
		m += 4;
		if (off == 0 || off > (size_t) (o - d) || m > (size_t) (oe - o)) return 0;
		if (off >= 16 && m <= 16 && oe - o >= 16) memcpy(o, o - off, 16); else PT_Repeat(o, off, m);
		o += m;
	}
}
