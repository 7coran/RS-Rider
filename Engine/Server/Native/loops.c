// The two arithmetic loops of Big/Fast.cs once more in C, only to see whether C# leaves speed behind (NetLab loops).
// gcc -O3 -march=native -ffp-contract=off -fno-math-errno -shared -fPIC loops.c -o libloops.so
#include <immintrin.h>
#include <math.h>
#include <stdint.h>
typedef struct { float X, Y, Z, Fx, Fy, Fz, Gx, Gz; } Eye;

// as a C programmer would write it; the compiler picks the instructions
int keys_plain(const float* restrict x, const float* restrict y, const float* restrict z, const uint8_t* restrict slot, int n, const Eye* e, float range, float* restrict k)
{
    int found = 0; const float m = range * range, X = e->X, Y = e->Y, Z = e->Z, Fx = e->Fx, Fy = e->Fy, Fz = e->Fz;
    for (int i = 0; i < n; i++)
    {
        float dx = x[i] - X, dy = y[i] - Y, dz = z[i] - Z, d2 = dx * dx + dy * dy + dz * dz, d = sqrtf(d2);
        d = (d < 70.f) & (dx * Fx + dy * Fy + dz * Fz > .985f * d) ? d * .3f : d;
        d = (d > 12.f) & (dx * Fx + dz * Fz < .5f * sqrtf(dx * dx + dz * dz)) ? d * 1.5f : d;
        d = slot[i] != 255 ? d * .8f : d; int in = d2 <= m; k[i] = in ? d : INFINITY; found += in;
    }
    return found;
}

int keys_avx2(const float* x, const float* y, const float* z, const uint8_t* slot, int n, const Eye* e, float range, float* k)
{
    int found = 0; __m256 ex = _mm256_set1_ps(e->X), ey = _mm256_set1_ps(e->Y), ez = _mm256_set1_ps(e->Z), fx = _mm256_set1_ps(e->Fx), fy = _mm256_set1_ps(e->Fy), fz = _mm256_set1_ps(e->Fz), most = _mm256_set1_ps(range * range), inf = _mm256_set1_ps(INFINITY), one = _mm256_set1_ps(1);
    for (int i = 0; i < n; i += 8)
    {
        __m256 dx = _mm256_sub_ps(_mm256_loadu_ps(x + i), ex), dy = _mm256_sub_ps(_mm256_loadu_ps(y + i), ey), dz = _mm256_sub_ps(_mm256_loadu_ps(z + i), ez), xx = _mm256_mul_ps(dx, dx), zz = _mm256_mul_ps(dz, dz), d2 = _mm256_add_ps(_mm256_add_ps(xx, _mm256_mul_ps(dy, dy)), zz), far = _mm256_cmp_ps(d2, most, _CMP_GT_OQ);
        int miss = _mm256_movemask_ps(far); if (miss == 255) { _mm256_storeu_ps(k + i, inf); continue; } found += 8 - __builtin_popcount(miss);
        __m256 d = _mm256_sqrt_ps(d2), ahead = _mm256_mul_ps(dx, fx), flat = _mm256_add_ps(ahead, _mm256_mul_ps(dz, fz));
        __m256 aim = _mm256_and_ps(_mm256_cmp_ps(d, _mm256_set1_ps(70), _CMP_LT_OQ), _mm256_cmp_ps(_mm256_add_ps(_mm256_add_ps(ahead, _mm256_mul_ps(dy, fy)), _mm256_mul_ps(dz, fz)), _mm256_mul_ps(_mm256_set1_ps(.985f), d), _CMP_GT_OQ)); d = _mm256_mul_ps(d, _mm256_blendv_ps(one, _mm256_set1_ps(.3f), aim));
        __m256 behind = _mm256_and_ps(_mm256_cmp_ps(d, _mm256_set1_ps(12), _CMP_GT_OQ), _mm256_cmp_ps(flat, _mm256_mul_ps(_mm256_set1_ps(.5f), _mm256_sqrt_ps(_mm256_add_ps(xx, zz))), _CMP_LT_OQ)); d = _mm256_mul_ps(d, _mm256_blendv_ps(one, _mm256_set1_ps(1.5f), behind));
        __m256 unknown = _mm256_castsi256_ps(_mm256_cmpeq_epi32(_mm256_cvtepu8_epi32(_mm_loadl_epi64((const __m128i*)(slot + i))), _mm256_set1_epi32(255))); d = _mm256_mul_ps(d, _mm256_blendv_ps(_mm256_set1_ps(.8f), one, unknown)); _mm256_storeu_ps(k + i, _mm256_blendv_ps(d, inf, far));
    }
    return found;
}
#ifdef __AVX512F__
int keys_avx512(const float* x, const float* y, const float* z, const uint8_t* slot, int n, const Eye* e, float range, float* k)
{
    int found = 0; __m512 ex = _mm512_set1_ps(e->X), ey = _mm512_set1_ps(e->Y), ez = _mm512_set1_ps(e->Z), fx = _mm512_set1_ps(e->Fx), fy = _mm512_set1_ps(e->Fy), fz = _mm512_set1_ps(e->Fz), most = _mm512_set1_ps(range * range), inf = _mm512_set1_ps(INFINITY);
    for (int i = 0; i < n; i += 16)
    {
        __m512 dx = _mm512_sub_ps(_mm512_loadu_ps(x + i), ex), dy = _mm512_sub_ps(_mm512_loadu_ps(y + i), ey), dz = _mm512_sub_ps(_mm512_loadu_ps(z + i), ez), xx = _mm512_mul_ps(dx, dx), zz = _mm512_mul_ps(dz, dz), d2 = _mm512_add_ps(_mm512_add_ps(xx, _mm512_mul_ps(dy, dy)), zz);
        __mmask16 in = _mm512_cmp_ps_mask(d2, most, _CMP_LE_OQ); if (!in) { _mm512_storeu_ps(k + i, inf); continue; } found += __builtin_popcount(in);
        __m512 d = _mm512_sqrt_ps(d2), ahead = _mm512_mul_ps(dx, fx), flat = _mm512_add_ps(ahead, _mm512_mul_ps(dz, fz));
        __mmask16 aim = _mm512_cmp_ps_mask(d, _mm512_set1_ps(70), _CMP_LT_OQ) & _mm512_cmp_ps_mask(_mm512_add_ps(_mm512_add_ps(ahead, _mm512_mul_ps(dy, fy)), _mm512_mul_ps(dz, fz)), _mm512_mul_ps(_mm512_set1_ps(.985f), d), _CMP_GT_OQ); d = _mm512_mask_mul_ps(d, aim, d, _mm512_set1_ps(.3f));
        __mmask16 behind = _mm512_cmp_ps_mask(d, _mm512_set1_ps(12), _CMP_GT_OQ) & _mm512_cmp_ps_mask(flat, _mm512_mul_ps(_mm512_set1_ps(.5f), _mm512_sqrt_ps(_mm512_add_ps(xx, zz))), _CMP_LT_OQ); d = _mm512_mask_mul_ps(d, behind, d, _mm512_set1_ps(1.5f));
        __mmask16 known = _mm512_cmpneq_epi32_mask(_mm512_cvtepu8_epi32(_mm_loadu_si128((const __m128i*)(slot + i))), _mm512_set1_epi32(255)); d = _mm512_mask_mul_ps(d, known, d, _mm512_set1_ps(.8f)); _mm512_storeu_ps(k + i, _mm512_mask_mov_ps(inf, in, d));
    }
    return found;
}
#endif
