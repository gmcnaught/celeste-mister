/* celfont.c - Celeste's text a size larger, from the game's own font (prepare.sh).
 *
 *     celfont CONTENT SIZE
 *
 * The languages that write with Renogare (english, French, German, Italian, Spanish, Brazilian Portuguese) set its
 * size 64 in Content/Dialog/LANGUAGE.txt.export, the file the game reads in place of LANGUAGE.txt when it is there.
 * The game draws the text with the font's face of the first size at or above that one (PixelFont.Get), and lays it
 * out by that face's own metrics, unscaled: a size between the faces it has (64, 192) takes the 192 face's spacing,
 * letters and lines far apart. So a size of its own needs a face of its own: renogareSIZE.fnt (BMFont XML) and its
 * page renogareSIZE_0.png in Content/Dialog/Fonts, loaded as the others are (Fonts.Prepare takes every .fnt there).
 *
 * The face is the 192 one made smaller, glyph by glyph: renogare192.fnt's glyphs, cut from renogare192_0 in the GUI
 * atlas (Content/Graphics/Atlases/Gui.meta and its .data), resampled with a Lanczos filter (support 3) at SIZE/192,
 * each placed at its offset's fraction of a pixel; offsets floored, advances, line height, base and kerning rounded
 * (half to even). The page: white, the glyphs' coverage in its alpha. Then every Renogare language's export gets
 * SIZE in place of its size (4 bytes, in place). A face already there is kept; SIZE 64 or 192 makes none (the game's
 * own), so 64 puts the game's size back.
 *
 * Exit status 0, or 1 with a message on stderr.
 */
#define _FILE_OFFSET_BITS 64     /* readdir on a 32-bit system: a large inode number fails it without this */
#include <dirent.h>
#include <errno.h>
#include <math.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/stat.h>
#include <unistd.h>

#define STB_IMAGE_WRITE_IMPLEMENTATION
#include "stb_image_write.h"

static const char *content;

static __attribute__((noreturn)) void die(const char *fmt, const char *a)
{
    fprintf(stderr, "celfont: ");
    fprintf(stderr, fmt, a);
    fprintf(stderr, "\n");
    exit(1);
}

static uint8_t *slurp(const char *path, size_t *n)
{
    FILE *f = fopen(path, "rb");
    if (!f)
        die("can't read %s", path);
    fseek(f, 0, SEEK_END);
    long len = ftell(f);
    fseek(f, 0, SEEK_SET);
    uint8_t *b = malloc(len + 1);
    if (!b || fread(b, 1, len, f) != (size_t)len)
        die("can't read %s", path);
    fclose(f);
    b[len] = 0;
    *n = len;
    return b;
}

/* .NET's BinaryReader: a string is its UTF-8 length (7 bits a byte, low first) and its bytes */
struct rd { const uint8_t *b; size_t n, o; int bad; };

static uint32_t rd_bytes(struct rd *r, int k)
{
    uint32_t v = 0;
    if (r->o + k > r->n) { r->bad = 1; return 0; }
    for (int i = 0; i < k; i++)
        v |= (uint32_t)r->b[r->o + i] << (8 * i);
    r->o += k;
    return v;
}

static int rd_str(struct rd *r, char *out, size_t cap)
{
    size_t len = 0;
    for (int sh = 0;; sh += 7) {
        if (r->o >= r->n || sh > 28) { r->bad = 1; return 0; }
        uint8_t c = r->b[r->o++];
        len |= (size_t)(c & 0x7f) << sh;
        if (c < 0x80)
            break;
    }
    if (r->o + len > r->n) { r->bad = 1; return 0; }
    if (out) {
        size_t k = len < cap - 1 ? len : cap - 1;
        memcpy(out, r->b + r->o, k);
        out[k] = 0;
    }
    r->o += len;
    return 1;
}

/* ---- the 192 face's page out of the GUI atlas: its alpha, the page's full size ---- */
static uint8_t *page192(int *pw, int *ph)
{
    char path[4096], data[256] = "", name[512];
    snprintf(path, sizeof path, "%s/Graphics/Atlases/Gui.meta", content);
    size_t n;
    uint8_t *meta = slurp(path, &n);
    struct rd r = {meta, n, 0, 0};
    int16_t sub[8];
    int found = 0;
    rd_bytes(&r, 4);
    rd_str(&r, NULL, 0);
    rd_bytes(&r, 4);
    int files = (int16_t)rd_bytes(&r, 2);
    for (int f = 0; f < files && !found && !r.bad; f++) {
        rd_str(&r, data, sizeof data);
        int subs = (int16_t)rd_bytes(&r, 2);
        for (int s = 0; s < subs && !r.bad; s++) {
            rd_str(&r, name, sizeof name);
            for (int i = 0; i < 8; i++)
                sub[i] = (int16_t)rd_bytes(&r, 2);
            if (!r.bad && !strcmp(name, "renogare192_0")) { found = 1; break; }
        }
    }
    if (!found)
        die("no renogare192_0 in %s", path);
    free(meta);
    /* x, y, width, height in the atlas; the page's own offset of that and its size (trimmed of empty edges) */
    int x = sub[0], y = sub[1], w = sub[2], h = sub[3], fx = sub[4], fy = sub[5], fw = sub[6], fh = sub[7];

    /* DATA.data: width, height, a byte for alpha, then runs: a count, then alpha and (when it isn't 0) BGR,
       or BGR alone in an atlas without alpha */
    for (char *p = data; *p; p++)
        if (*p == '\\')
            *p = '/';
    snprintf(path, sizeof path, "%s/Graphics/Atlases/%s.data", content, data);
    uint8_t *d = slurp(path, &n);
    if (n < 9)
        die("%s is too short", path);
    int aw = d[0] | d[1] << 8 | d[2] << 16 | d[3] << 24, ah = d[4] | d[5] << 8 | d[6] << 16 | d[7] << 24;
    int alpha = d[8] == 1;
    if (aw <= 0 || ah <= 0 || x < 0 || y < 0 || x + w > aw || y + h > ah || fx > 0 || fy > 0 ||
        w - fx > fw || h - fy > fh)
        die("renogare192_0 doesn't fit %s", path);
    uint8_t *page = calloc((size_t)fw * fh, 1);
    size_t p = 9, i = 0, end = (size_t)aw * (y + h);
    while (i < end) {
        if (p >= n)
            die("%s ends early", path);
        int run = d[p], a = 255;
        if (alpha) {
            if (p + 2 > n)
                die("%s ends early", path);
            a = d[p + 1];
            p += a ? 5 : 2;
        } else {
            p += 4;
        }
        for (; run > 0 && i < end; run--, i++) {
            int ax = i % aw, ay = i / aw;
            if (ay >= y && ax >= x && ax < x + w)
                page[(size_t)(ay - y - fy) * fw + (ax - x - fx)] = a;
        }
    }
    free(d);
    *pw = fw;
    *ph = fh;
    return page;
}

/* ---- resampling: PIL's (Image.resize with box), a pass along each axis, 8 bits between them ---- */
static double lanczos(double x)
{
    if (x == 0)
        return 1;
    if (x <= -3 || x >= 3)
        return 0;
    return 3 * sin(M_PI * x) * sin(M_PI * x / 3) / (M_PI * M_PI * x * x);
}

struct taps { int *first, *count; double *w; int k; };

static struct taps coeffs(int in, double in0, double in1, int out)
{
    double scale = (in1 - in0) / out, fs = scale < 1 ? 1 : scale, support = 3 * fs;
    struct taps t;
    t.k = (int)ceil(support) * 2 + 1;
    t.first = malloc(out * sizeof(int));
    t.count = malloc(out * sizeof(int));
    t.w = calloc((size_t)out * t.k, sizeof(double));
    for (int o = 0; o < out; o++) {
        double c = in0 + (o + 0.5) * scale, sum = 0;
        int lo = (int)(c - support + 0.5), hi = (int)(c + support + 0.5);
        if (lo < 0) lo = 0;
        if (hi > in) hi = in;
        if (hi - lo > t.k) hi = lo + t.k;
        double *w = t.w + (size_t)o * t.k;
        for (int j = lo; j < hi; j++)
            sum += w[j - lo] = lanczos((j - c + 0.5) / fs);
        for (int j = lo; j < hi && sum != 0; j++)
            w[j - lo] /= sum;
        t.first[o] = lo;
        t.count[o] = hi > lo ? hi - lo : 0;
    }
    return t;
}

static uint8_t clip8(double v)
{
    v = floor(v + 0.5);
    return v < 0 ? 0 : v > 255 ? 255 : (uint8_t)v;
}

/* src (sw x sh), the box (bx0, by0)-(bx1, by1) of it into out (ow x oh) */
static void resample(const uint8_t *src, int sw, int sh, double bx0, double by0, double bx1, double by1,
                     uint8_t *out, int ow, int oh)
{
    struct taps tx = coeffs(sw, bx0, bx1, ow), ty = coeffs(sh, by0, by1, oh);
    uint8_t *mid = malloc((size_t)ow * sh);
    for (int y = 0; y < sh; y++)
        for (int x = 0; x < ow; x++) {
            double v = 0;
            const double *w = tx.w + (size_t)x * tx.k;
            for (int j = 0; j < tx.count[x]; j++)
                v += w[j] * src[(size_t)y * sw + tx.first[x] + j];
            mid[(size_t)y * ow + x] = clip8(v);
        }
    for (int y = 0; y < oh; y++)
        for (int x = 0; x < ow; x++) {
            double v = 0;
            const double *w = ty.w + (size_t)y * ty.k;
            for (int j = 0; j < ty.count[y]; j++)
                v += w[j] * mid[(size_t)(ty.first[y] + j) * ow + x];
            out[(size_t)y * ow + x] = clip8(v);
        }
    free(mid);
    free(tx.first); free(tx.count); free(tx.w);
    free(ty.first); free(ty.count); free(ty.w);
}

/* ---- BMFont XML: an attribute's number in the tag at p ---- */
static int attr(const char *p, const char *name, int *v)
{
    const char *end = strchr(p, '>');
    size_t k = strlen(name);
    for (const char *q = strstr(p, name); q && (!end || q < end); q = strstr(q + 1, name))
        if ((q[-1] == ' ' || q[-1] == '\t' || q[-1] == '\n') && q[k] == '=' && q[k + 1] == '"') {
            *v = atoi(q + k + 2);
            return 1;
        }
    return 0;
}

struct glyph { int id, x, y, w, h, xo, yo, xa; uint8_t *im; int ow, oh, ox, oy, px, py; };

static int wfile(const char *path, const void *b, size_t n)
{
    FILE *f = fopen(path, "wb");
    if (!f)
        return 0;
    int ok = fwrite(b, 1, n, f) == n;
    return fclose(f) == 0 && ok;
}

struct buf { uint8_t *b; size_t n, cap; };

static void put(void *ctx, void *data, int n)
{
    struct buf *o = ctx;
    if (o->n + n > o->cap) {
        o->cap = (o->n + n) * 2;
        o->b = realloc(o->b, o->cap);
    }
    memcpy(o->b + o->n, data, n);
    o->n += n;
}

static void make_face(int size)
{
    char path[4096], tmp[4200];
    double s = size / 192.0;
    size_t n;
    snprintf(path, sizeof path, "%s/Dialog/Fonts/renogare192.fnt", content);
    char *fnt = (char *)slurp(path, &n);
    int line = 0, base = 0;
    char *common = strstr(fnt, "<common ");
    if (!common || !attr(common, "lineHeight", &line) || !attr(common, "base", &base))
        die("no <common> in %s", path);

    int pw, ph;
    uint8_t *page = page192(&pw, &ph);

    int cap = 256, count = 0;
    struct glyph *g = malloc(cap * sizeof *g);
    for (char *c = strstr(fnt, "<char "); c; c = strstr(c + 1, "<char ")) {
        struct glyph q = {0};
        if (!attr(c, "id", &q.id) || !attr(c, "x", &q.x) || !attr(c, "y", &q.y) || !attr(c, "width", &q.w) ||
            !attr(c, "height", &q.h) || !attr(c, "xoffset", &q.xo) || !attr(c, "yoffset", &q.yo) ||
            !attr(c, "xadvance", &q.xa))
            die("a <char> without its numbers in %s", path);
        if (q.w > 1 && q.h > 1) {
            if (q.x < 0 || q.y < 0 || q.x + q.w > pw || q.y + q.h > ph)
                die("a glyph outside the page in %s", path);
            /* the glyph with 4 empty pixels around it, resampled from its offset's fraction of a pixel on */
            const int P = 4;
            int sw = q.w + 2 * P, sh = q.h + 2 * P;
            uint8_t *pad = calloc((size_t)sw * sh, 1);
            for (int y = 0; y < q.h; y++)
                memcpy(pad + (size_t)(y + P) * sw + P, page + (size_t)(q.y + y) * pw + q.x, q.w);
            q.ox = (int)floor(q.xo * s);
            q.oy = (int)floor(q.yo * s);
            double fx = q.xo * s - q.ox, fy = q.yo * s - q.oy;
            q.ow = (int)ceil(q.xo * s + q.w * s) - q.ox;
            q.oh = (int)ceil(q.yo * s + q.h * s) - q.oy;
            double bx0 = P - fx / s, by0 = P - fy / s;
            q.im = malloc((size_t)q.ow * q.oh);
            resample(pad, sw, sh, bx0, by0, bx0 + q.ow / s, by0 + q.oh / s, q.im, q.ow, q.oh);
            free(pad);
        }
        if (count == cap)
            g = realloc(g, (cap *= 2) * sizeof *g);
        g[count++] = q;
    }
    if (!count)
        die("no glyphs in %s", path);
    free(page);

    /* the page: rows of glyphs 2 pixels apart, 1024 wide, its height the next power of 2 */
    const int W = 1024;
    int X = 0, Y = 0, rowh = 0;
    for (int i = 0; i < count; i++) {
        if (!g[i].im)
            continue;
        if (g[i].ow + 2 > W)
            die("a glyph wider than the page in %s", path);
        if (X + g[i].ow + 2 > W) { X = 0; Y += rowh + 2; rowh = 0; }
        g[i].px = X;
        g[i].py = Y;
        X += g[i].ow + 2;
        if (g[i].oh > rowh) rowh = g[i].oh;
    }
    int H = 1;
    while (H < Y + rowh + 2)
        H <<= 1;
    uint8_t *rgba = calloc((size_t)W * H, 4);
    for (size_t i = 0; i < (size_t)W * H; i++)
        rgba[4 * i] = rgba[4 * i + 1] = rgba[4 * i + 2] = 255;
    for (int i = 0; i < count; i++)
        for (int y = 0; g[i].im && y < g[i].oh; y++)
            for (int x = 0; x < g[i].ow; x++)
                rgba[4 * ((size_t)(g[i].py + y) * W + g[i].px + x) + 3] = g[i].im[(size_t)y * g[i].ow + x];

    struct buf png = {0}, xml = {0};
    if (!stbi_write_png_to_func(put, &png, W, H, 4, rgba, W * 4))
        die("couldn't make the page%s", "");
    free(rgba);

    char l[512];
#define OUT(...) do { int k_ = snprintf(l, sizeof l, __VA_ARGS__); put(&xml, l, k_); } while (0)
    OUT("<?xml version=\"1.0\"?>\n<font>\n");
    OUT("  <info face=\"Renogare\" size=\"%d\" bold=\"0\" italic=\"0\" charset=\"\" unicode=\"1\" stretchH=\"100\" "
        "smooth=\"1\" aa=\"4\" padding=\"0,0,0,0\" spacing=\"1,1\" outline=\"0\"/>\n", size);
    OUT("  <common lineHeight=\"%d\" base=\"%d\" scaleW=\"%d\" scaleH=\"%d\" pages=\"1\" packed=\"0\" alphaChnl=\"0\" "
        "redChnl=\"4\" greenChnl=\"4\" blueChnl=\"4\"/>\n", (int)nearbyint(line * s), (int)nearbyint(base * s), W, H);
    OUT("  <pages>\n    <page id=\"0\" file=\"renogare%d_0.png\" />\n  </pages>\n", size);
    OUT("  <chars count=\"%d\">\n", count);
    for (int i = 0; i < count; i++) {
        struct glyph *q = &g[i];
        if (q->im)
            OUT("    <char id=\"%d\" x=\"%d\" y=\"%d\" width=\"%d\" height=\"%d\" xoffset=\"%d\" yoffset=\"%d\" "
                "xadvance=\"%d\" page=\"0\" chnl=\"15\" />\n", q->id, q->px, q->py, q->ow, q->oh, q->ox, q->oy,
                (int)nearbyint(q->xa * s));
        else    /* a space: a pixel of the page's empty corner */
            OUT("    <char id=\"%d\" x=\"%d\" y=\"0\" width=\"1\" height=\"1\" xoffset=\"0\" yoffset=\"%d\" "
                "xadvance=\"%d\" page=\"0\" chnl=\"15\" />\n", q->id, W - 2, (int)nearbyint(q->yo * s),
                (int)nearbyint(q->xa * s));
        free(q->im);
    }
    OUT("  </chars>\n");
    char *ks = strstr(fnt, "<kernings");
    if (ks) {
        int kc = 0;
        for (char *k = strstr(ks, "<kerning "); k; k = strstr(k + 1, "<kerning "))
            kc++;
        OUT("  <kernings count=\"%d\">\n", kc);
        for (char *k = strstr(ks, "<kerning "); k; k = strstr(k + 1, "<kerning ")) {
            int a, b, amount;
            if (!attr(k, "first", &a) || !attr(k, "second", &b) || !attr(k, "amount", &amount))
                die("a <kerning> without its numbers in %s", path);
            OUT("    <kerning first=\"%d\" second=\"%d\" amount=\"%d\" />\n", a, b, (int)nearbyint(amount * s));
        }
        OUT("  </kernings>\n");
    }
    OUT("</font>\n");
#undef OUT
    free(g);
    free(fnt);

    /* the page first, the .fnt (which the game looks for) last; each beside itself, then in its place */
    snprintf(path, sizeof path, "%s/Dialog/Fonts/renogare%d_0.png", content, size);
    snprintf(tmp, sizeof tmp, "%s.part", path);
    if (!wfile(tmp, png.b, png.n) || (unlink(path), rename(tmp, path)))
        die("couldn't write %s", path);
    snprintf(path, sizeof path, "%s/Dialog/Fonts/renogare%d.fnt", content, size);
    snprintf(tmp, sizeof tmp, "%s.part", path);
    if (!wfile(tmp, xml.b, xml.n) || (unlink(path), rename(tmp, path)))
        die("couldn't write %s", path);
    free(png.b);
    free(xml.b);
    printf("made renogare%d\n", size);
}

/* ---- the languages: Language.FromExport's id, label, icon, order (int), font face, font size (float) ---- */
static void set_size(const char *path, int size)
{
    size_t n;
    uint8_t *b = slurp(path, &n);
    struct rd r = {b, n, 0, 0};
    char face[64];
    rd_str(&r, NULL, 0);
    rd_str(&r, NULL, 0);
    rd_str(&r, NULL, 0);
    rd_bytes(&r, 4);
    rd_str(&r, face, sizeof face);
    size_t at = r.o;
    uint32_t old = rd_bytes(&r, 4);
    free(b);
    if (r.bad)
        die("can't read %s", path);
    if (strcmp(face, "Renogare"))
        return;
    float f = size;
    uint32_t v;
    memcpy(&v, &f, 4);
    if (v == old)
        return;
    uint8_t le[4] = {v, v >> 8, v >> 16, v >> 24};
    FILE *o = fopen(path, "r+b");
    if (!o || fseek(o, at, SEEK_SET) || fwrite(le, 1, 4, o) != 4 || fclose(o))
        die("couldn't write %s", path);
    printf("%s: Renogare %d\n", path, size);
}

int main(int argc, char **argv)
{
    if (argc != 3 || atoi(argv[2]) < 16 || atoi(argv[2]) > 192) {
        fprintf(stderr, "usage: celfont CONTENT SIZE (16 to 192)\n");
        return 1;
    }
    content = argv[1];
    int size = atoi(argv[2]);
    char path[4096], png[4096];
    struct stat st;
    snprintf(path, sizeof path, "%s/Dialog/Fonts/renogare%d.fnt", content, size);
    snprintf(png, sizeof png, "%s/Dialog/Fonts/renogare%d_0.png", content, size);
    if (size != 64 && size != 192 && (stat(path, &st) || stat(png, &st)))
        make_face(size);

    snprintf(path, sizeof path, "%s/Dialog", content);
    DIR *d = opendir(path);
    if (!d)
        die("no %s", path);
    for (struct dirent *e; (errno = 0, e = readdir(d));) {
        size_t k = strlen(e->d_name);
        if (k > 11 && !strcmp(e->d_name + k - 11, ".txt.export")) {
            if (snprintf(path, sizeof path, "%s/Dialog/%s", content, e->d_name) >= (int)sizeof path)
                die("a path too long in %s/Dialog", content);
            set_size(path, size);
        }
    }
    if (errno)
        die("can't list %s/Dialog", content);
    closedir(d);
    return 0;
}
