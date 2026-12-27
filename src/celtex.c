/* celtex: the game's textures into one file as the port shows them (pndtex.h), so that a texture's first use reads and
 * unpacks a few hundred kB instead of decoding megabytes: 450 MB of .data make 25 MB.
 *   celtex CONTENT OUT [THREADS]    CONTENT/Graphics' .data files into OUT (OUT.part first)
 *   celtex check CONTENT OUT        the file against the .data files, pixel by pixel
 *   celtex splash CONTENT OUT       the game's Graphics/SplashScreen.png at 640 x 360 for splash.c
 *   celtex version OUT               0: a file of this version's
 * Progress on stderr: "progress DONE TOTAL" in files. */
#define _GNU_SOURCE
#include "pndtex.h"
#include "lz4hc.h"
#define STB_IMAGE_IMPLEMENTATION
#define STBI_ONLY_PNG
#define STBI_NO_STDIO
#include "stb_image.h"
#include <dirent.h>
#include <pthread.h>
#include <sys/stat.h>
#include <unistd.h>

static char **names; static int count, room, next, bad; static const char *content; static PT_Entry *entries; static FILE *out; static uint32_t end;
static pthread_mutex_t lock = PTHREAD_MUTEX_INITIALIZER;

static void Find(const char *dir)       /* dir is relative to CONTENT */
{
	char p[1024]; struct dirent *e; DIR *d; struct stat st;
	snprintf(p, sizeof p, "%s/%s", content, dir); if (!(d = opendir(p))) return;
	while ((e = readdir(d))) {
		size_t n = strlen(e->d_name); char *r;
		if (e->d_name[0] == '.' || asprintf(&r, "%s/%s", dir, e->d_name) < 0) continue;
		snprintf(p, sizeof p, "%s/%s", content, r);
		if (n > 5 && !strcmp(e->d_name + n - 5, ".data")) {
			if (count == room) names = realloc(names, (room = room * 2 + 256) * sizeof *names);
			names[count++] = r; continue;
		}
		if (stat(p, &st) == 0 && S_ISDIR(st.st_mode)) Find(r);
		free(r);
	}
	closedir(d);
}
/* the order in the file: what the start and the menus show, then the levels' */
static int Rank(const char *s)
{
	static const char *first[] = { "Atlases/Overworld/", "Atlases/Opening/", "Atlases/Gui", "Atlases/Mountain/", "Atlases/Gameplay", "Atlases/FileSelect", "Atlases/Journal", "Atlases/Checkpoints/", "Atlases/Misc/", "Atlases/Portraits/" }; int i;
	for (i = 0; i < 10; i += 1) if (strstr(s, first[i])) return i;
	return 10;
}
static int ByRank(const void *a, const void *b) { const char *x = *(char **) a, *y = *(char **) b; int d = Rank(x) - Rank(y); return d ? d : strcmp(x, y); }
static int ByHash(const void *a, const void *b) { uint64_t x = ((PT_Entry *) a)->hash, y = ((PT_Entry *) b)->hash; return x < y ? -1 : x > y; }

static void *Work(void *u)
{
	(void) u;
	for (;;) {
		int i, n, m, y, r; char p[1024]; int32_t kw, kh, wh[2] = { 0, 0 }; uint8_t *d, *z; FILE *f; struct stat st;
		pthread_mutex_lock(&lock); i = next < count && !bad ? next++ : -1; if (i >= 0 && i % 8 == 0) fprintf(stderr, "progress %d %d\n", i, count); pthread_mutex_unlock(&lock);
		if (i < 0) return NULL;
		snprintf(p, sizeof p, "%s/%s", content, names[i]);
		d = PT_Decode(p, strstr(names[i], "/Gameplay") != NULL, 0, &kw, &kh);
		if (d && (f = fopen(p, "rb"))) { if (fread(wh, 4, 2, f) != 2) wh[0] = 0; fclose(f); }
		if (!d || !wh[0] || stat(p, &st)) { fprintf(stderr, "celtex: cannot read %s\n", p); bad = 1; free(d); return NULL; }
		r = PT_Rows(kw); n = kw * r * 4; z = malloc((size_t) (LZ4_compressBound(n) + 4) * ((kh + r - 1) / r));
		for (y = m = 0; z && y < kh; y += r) {
			int k = LZ4_compress_HC((char *) d + (size_t) y * kw * 4, (char *) z + m + 4, (y + r > kh ? kh - y : r) * kw * 4, LZ4_compressBound(n), 6); uint32_t c = k;
			if (k <= 0) { m = 0; break; }
			memcpy(z + m, &c, 4); m += 4 + k;
		}
		pthread_mutex_lock(&lock);
		if (m <= 0 || fwrite(z, 1, m, out) != (size_t) m) { fprintf(stderr, "celtex: cannot write (%s)\n", names[i]); bad = 1; }
		entries[i] = (PT_Entry) { PT_Hash(names[i]), end, m, wh[0], wh[1], kw, kh, st.st_size, Rank(names[i]) }; end += m;
		pthread_mutex_unlock(&lock); free(d); free(z);
	}
}

static int Same(const uint8_t *z, size_t size, const uint8_t *a, int kw, int kh)
{
	int y, r = PT_Rows(kw), good = 1; const uint8_t *e = z + size; uint8_t *b = malloc((size_t) r * kw * 4); uint32_t c = 0;
	for (y = 0; y < kh && good; y += r) {
		size_t n = (size_t) (y + r > kh ? kh - y : r) * kw * 4;
		good = e - z >= 4 && (memcpy(&c, z, 4), c <= (size_t) (e - z - 4)) && PT_Unpack(z + 4, c, b, n) && !memcmp(b, a + (size_t) y * kw * 4, n); z += 4 + c;
	}
	free(b); return good && z == e;
}

static int Check(const char *file)
{
	size_t size; uint8_t *c = PT_File(file, &size); uint32_t n; int i, k, wrong = 0;
	if (!c || size < 16 || memcmp(c, PT_MAGIC, 8)) { fprintf(stderr, "celtex: %s is not a cache\n", file); return 1; }
	memcpy(&n, c + 8, 4); if ((int) n != count) { fprintf(stderr, "celtex: %u entries, %d files\n", n, count); return 1; }
	for (i = 0; i < count; i += 1) {
		char p[1024]; int32_t kw, kh; uint64_t h = PT_Hash(names[i]); PT_Entry *e = (PT_Entry *) (c + 16); uint8_t *a;
		for (k = 0; k < count && e[k].hash != h; k += 1) ;
		snprintf(p, sizeof p, "%s/%s", content, names[i]); a = PT_Decode(p, strstr(names[i], "/Gameplay") != NULL, 0, &kw, &kh);
		if (k == count || e[k].kw != kw || e[k].kh != kh || !Same(c + e[k].at, e[k].size, a, kw, kh)) { fprintf(stderr, "differs: %s\n", names[i]); wrong += 1; }
		free(a);
	}
	printf("%d textures, %d differ\n", count, wrong); return wrong != 0;
}

static int Splash(const char *file)
{
	char p[1024]; size_t size; int w, h, c, x, y, i, j; int32_t wh[2] = { 640, 360 }; uint8_t *f, *a, *o; FILE *out;
	snprintf(p, sizeof p, "%s/Graphics/SplashScreen.png", content);
	if (!(f = PT_File(p, &size)) || !(a = stbi_load_from_memory(f, size, &w, &h, &c, 3)) || w % 640 || h != w / 640 * 360) { fprintf(stderr, "celtex: no picture of 16:9 in %s\n", p); return 1; }
	c = w / 640; o = malloc(640 * 360 * 3);
	for (y = 0; y < 360; y += 1) for (x = 0; x < 640; x += 1) for (i = 0; i < 3; i += 1) {
		int sum = 0; for (j = 0; j < c * c; j += 1) sum += a[((size_t) (y * c + j / c) * w + x * c + j % c) * 3 + i];
		o[(y * 640 + x) * 3 + i] = (sum + c * c / 2) / (c * c);
	}
	if (!(out = fopen(file, "wb")) || fwrite(wh, 4, 2, out) != 2 || fwrite(o, 640 * 3, 360, out) != 360 || fclose(out)) { perror(file); return 1; }
	return 0;
}

int main(int n, char **v)
{
	char part[1024]; int i, threads; uint32_t head[2]; pthread_t t[8]; int check = n > 3 && !strcmp(v[1], "check");
	if (n == 3 && !strcmp(v[1], "version")) { char m[8]; FILE *f = fopen(v[2], "rb"); return !f || fread(m, 1, 8, f) != 8 || memcmp(m, PT_MAGIC, 8); }
	if (n > 3 && !strcmp(v[1], "splash")) { content = v[2]; return Splash(v[3]); }
	if (n < 3) { fprintf(stderr, "celtex [check] CONTENT OUT [THREADS]\n"); return 2; }
	content = v[1 + check]; Find("Graphics"); qsort(names, count, sizeof *names, ByRank);
	if (!count) { fprintf(stderr, "celtex: no textures in %s/Graphics\n", content); return 1; }
	if (check) return Check(v[3]);
	threads = n > 3 ? atoi(v[3]) : 2; if (threads < 1 || threads > 8) threads = 2;
	snprintf(part, sizeof part, "%s.part", v[2]); if (!(out = fopen(part, "wb"))) { perror(part); return 1; }
	setvbuf(out, NULL, _IOFBF, 4 << 20);        /* the card is mounted sync: large writes only */
	entries = calloc(count, sizeof *entries); end = 16 + count * sizeof *entries; head[0] = count; head[1] = 0;
	fwrite(PT_MAGIC, 1, 8, out); fwrite(head, 4, 2, out); fwrite(entries, sizeof *entries, count, out);
	for (i = 0; i < threads; i += 1) pthread_create(&t[i], NULL, Work, NULL);
	for (i = 0; i < threads; i += 1) pthread_join(t[i], NULL);
	qsort(entries, count, sizeof *entries, ByHash);
	for (i = 1; i < count; i += 1) if (entries[i].hash == entries[i - 1].hash) { fprintf(stderr, "celtex: two names with one hash\n"); bad = 1; }
	fseek(out, 16, SEEK_SET); if (fwrite(entries, sizeof *entries, count, out) != (size_t) count || fflush(out) || fsync(fileno(out)) || fclose(out)) bad = 1;
	if (bad) { unlink(part); return 1; }
	unlink(v[2]); if (rename(part, v[2])) { perror(v[2]); return 1; }      /* (removed first: a rename over a file leaks space on exFAT) */
	fprintf(stderr, "progress %d %d\n", count, count); return 0;
}
