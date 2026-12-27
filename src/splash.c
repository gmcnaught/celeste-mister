/* splash: one picture on the ES2 core and out again, before the game's 5 s until its first (run.sh): a core just loaded
 * stays black until a frame is finished, and Mono needs seconds before the game opens its window.
 *   splash FILE    FILE: width, height (int32), RGB rows from the top (celtex splash). The size of the screen: PND_MODE.
 * The picture stands until the next program's first frame. */
#include <SDL_egl.h>
#include <SDL_opengles2.h>
#include <stdint.h>
#include <stdio.h>
#include <stdlib.h>
#include <unistd.h>

static GLuint Shader(GLenum kind, const char *text) { GLuint s = glCreateShader(kind); glShaderSource(s, 1, &text, NULL); glCompileShader(s); return s; }

int main(int n, char **v)
{
	static const EGLint want[] = { EGL_SURFACE_TYPE, EGL_PBUFFER_BIT, EGL_RENDERABLE_TYPE, EGL_OPENGL_ES2_BIT, EGL_RED_SIZE, 8, EGL_GREEN_SIZE, 8, EGL_BLUE_SIZE, 8, EGL_NONE }, two[] = { EGL_CONTEXT_CLIENT_VERSION, 2, EGL_NONE };
	EGLDisplay d; EGLConfig c; EGLint k, size[] = { EGL_WIDTH, 320, EGL_HEIGHT, 240, EGL_NONE }; EGLSurface s; EGLContext x; FILE *f; int32_t wh[2]; uint8_t *p; GLuint t, prog; int w, h, i; float a, b;
	const char *mode = getenv("PND_MODE");
	alarm(4);       /* never in the game's way */
	if (n < 2 || !(f = fopen(v[1], "rb")) || fread(wh, 4, 2, f) != 2 || wh[0] < 1 || wh[1] < 1 || wh[0] > 2048 || wh[1] > 2048) return 1;
	p = malloc((size_t) wh[0] * wh[1] * 3); if (!p || fread(p, 3, (size_t) wh[0] * wh[1], f) != (size_t) wh[0] * wh[1]) return 1;
	if (mode && sscanf(mode, "%dx%d", &w, &h) == 2 && w > 0 && h > 0) size[1] = w, size[3] = h;
	w = size[1]; h = size[3];
	d = eglGetDisplay(EGL_DEFAULT_DISPLAY);
	if (!eglInitialize(d, NULL, NULL) || !eglChooseConfig(d, want, &c, 1, &k) || k < 1) return 1;
	eglBindAPI(EGL_OPENGL_ES_API); s = eglCreatePbufferSurface(d, c, size); x = eglCreateContext(d, c, EGL_NO_CONTEXT, two);
	if (s == EGL_NO_SURFACE || x == EGL_NO_CONTEXT || !eglMakeCurrent(d, s, s, x)) return 1;
	glGenTextures(1, &t); glBindTexture(GL_TEXTURE_2D, t); glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
	glTexImage2D(GL_TEXTURE_2D, 0, GL_RGB, wh[0], wh[1], 0, GL_RGB, GL_UNSIGNED_BYTE, p);
	glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MIN_FILTER, GL_LINEAR); glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_MAG_FILTER, GL_LINEAR);
	glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_S, GL_CLAMP_TO_EDGE); glTexParameteri(GL_TEXTURE_2D, GL_TEXTURE_WRAP_T, GL_CLAMP_TO_EDGE);
	prog = glCreateProgram(); glAttachShader(prog, Shader(GL_VERTEX_SHADER, "attribute vec4 p; varying vec2 t; void main() { gl_Position = vec4(p.xy, 0.0, 1.0); t = p.zw; }"));
	glAttachShader(prog, Shader(GL_FRAGMENT_SHADER, "precision mediump float; varying vec2 t; uniform sampler2D s; void main() { gl_FragColor = texture2D(s, t); }"));
	glBindAttribLocation(prog, 0, "p"); glLinkProgram(prog); glUseProgram(prog); glViewport(0, 0, w, h);
	/* the picture's shape kept, black beside it, as the game puts its own */
	a = b = 1; if ((int64_t) w * wh[1] > (int64_t) h * wh[0]) a = (float) h * wh[0] / wh[1] / w; else b = (float) w * wh[1] / wh[0] / h;
	{
		float q[16] = { -a, -b, 0, 1, a, -b, 1, 1, -a, b, 0, 0, a, b, 1, 0 };
		glVertexAttribPointer(0, 4, GL_FLOAT, GL_FALSE, 0, q); glEnableVertexAttribArray(0);
		for (i = 0; i < 2; i += 1) { glClearColor(0, 0, 0, 1); glClear(GL_COLOR_BUFFER_BIT); glDrawArrays(GL_TRIANGLE_STRIP, 0, 4); if (!eglSwapBuffers(d, s)) return 1; }
	}
	glFinish(); eglMakeCurrent(d, EGL_NO_SURFACE, EGL_NO_SURFACE, EGL_NO_CONTEXT); eglTerminate(d);
	return 0;
}
