// Stands in for NVIDIA's files on a computer without their card, to try Engine/Draw/Nvidia.cs: built with Streamline's own headers, it reads
// what the game hands over exactly as the real ones do, stops at anything that cannot be right, and "smooths" by simply enlarging the picture.
// sh tools/nvidia/try.sh STREAMLINE puts it together. It says nothing about how DLSS looks or how fast it is.
#include <vulkan/vulkan.h>
#include <dlfcn.h>
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <map>
#include "sl.h"
#include "sl_dlss.h"
#include "sl_dlss_g.h"
#include "sl_reflex.h"
#include "sl_pcl.h"
using namespace sl;
#define MUST(x) do { if (!(x)) { fprintf(stderr, "STAND-IN: %s:%d not so: %s\n", __FILE__, __LINE__, #x); fflush(stderr); _Exit(9); } } while (0)
#define OUT extern "C" __attribute__((visibility("default")))

static void* s_vk = dlopen("libvulkan.so.1", RTLD_NOW);
static VkDevice s_device; static bool s_started, s_frames; static uint32_t s_n, s_runs, s_shown;
static PFN_vkGetDeviceProcAddr s_way = (PFN_vkGetDeviceProcAddr)dlsym(s_vk, "vkGetDeviceProcAddr");
struct Token : FrameToken { uint32_t n{}; operator uint32_t() const override { return n; } } s_tokens[8];
static std::map<uint32_t, Resource> s_tags; static std::map<uint32_t, Extent> s_parts; static Constants s_now; static uint32_t s_told = ~0u, s_marks;
static DLSSOptions s_dlss;

template <class T> static void Shape(const T& t, size_t version) { MUST(t.structType == T::s_structType); MUST(t.structVersion == version); MUST(t.next == nullptr); }

static VKAPI_ATTR VkResult VKAPI_CALL MakeDevice(VkPhysicalDevice card, const VkDeviceCreateInfo* info, const VkAllocationCallbacks* a, VkDevice* device)
{ MUST(s_started); auto r = ((PFN_vkCreateDevice)dlsym(s_vk, "vkCreateDevice"))(card, info, a, device); s_device = *device; return r; }
OUT VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL vkGetDeviceProcAddr(VkDevice d, const char* name) { return s_way(d, name); }
OUT VKAPI_ATTR PFN_vkVoidFunction VKAPI_CALL vkGetInstanceProcAddr(VkInstance i, const char* name)
{ if (!strcmp(name, "vkCreateDevice")) return (PFN_vkVoidFunction)MakeDevice; return ((PFN_vkGetInstanceProcAddr)dlsym(s_vk, "vkGetInstanceProcAddr"))(i, name); }

OUT Result slInit(const Preferences& p, uint64_t version)
{
    Shape(p, kStructVersion1); MUST(version == kSDKVersion); MUST(p.renderAPI == RenderAPI::eVulkan); MUST(p.engine == EngineType::eCustom); MUST(p.logLevel == LogLevel::eDefault);
    MUST((uint64_t)p.flags == ((uint64_t)PreferenceFlags::eDisableCLStateTracking | (uint64_t)PreferenceFlags::eUseFrameBasedResourceTagging));
    MUST(p.numFeaturesToLoad == 3 || p.numFeaturesToLoad == 4); MUST(p.featuresToLoad[0] == kFeatureReflex && p.featuresToLoad[1] == kFeaturePCL && p.featuresToLoad[2] == kFeatureDLSS);
    if (p.numFeaturesToLoad == 4) MUST(p.featuresToLoad[3] == kFeatureDLSS_G);
    MUST(!strcmp(p.engineVersion, "1.0") && strlen(p.projectId) == 36 && !p.allocateCallback && !p.releaseCallback);
    p.logMessageCallback(LogType::eWarn, "the stand-in, not NVIDIA"); s_started = true; return Result::eOk;
}
OUT Result slShutdown() { fprintf(stderr, "STAND-IN: %u frames, %u smoothed, markers %x\n", s_n, s_runs, s_marks); return Result::eOk; }
OUT Result slIsFeatureSupported(Feature f, const AdapterInfo& a) { Shape(a, kStructVersion1); MUST(a.vkPhysicalDevice && !a.deviceLUID); return getenv("STANDIN_NO") ? Result::eErrorAdapterNotSupported : Result::eOk; }
OUT Result slGetNewFrameToken(FrameToken*& t, const uint32_t* n) { MUST(!n); s_n++; s_tokens[s_n % 8].n = s_n; t = &s_tokens[s_n % 8]; s_tags.clear(); return Result::eOk; }

static void Same(const float4x4& a, const float4x4& b)       // a * b leaves everything where it was
{
    for (int i = 0; i < 4; i++) for (int j = 0; j < 4; j++) { double s = 0; for (int k = 0; k < 4; k++) s += (double)(&a.row[i].x)[k] * (&b.row[k].x)[j]; MUST(fabs(s - (i == j)) < 2e-3); }
}
OUT Result slSetConstants(const Constants& c, const FrameToken& t, const ViewportHandle& v)
{
    Shape(c, kStructVersion2); Shape(v, kStructVersion1); MUST((uint32_t)t == s_n && (uint32_t)v == 0 && s_told != s_n); s_told = s_n; s_now = c;
    Same(c.cameraViewToClip, c.clipToCameraView); Same(c.clipToPrevClip, c.prevClipToClip); Same(c.clipToLensClip, c.clipToLensClip);
    MUST(fabs(c.jitterOffset.x) <= 0.5 && fabs(c.jitterOffset.y) <= 0.5 && c.mvecScale.x == -1 && c.mvecScale.y == -1 && c.cameraPinholeOffset.x == 0);
    MUST(fabs(c.cameraUp.x * c.cameraRight.x + c.cameraUp.y * c.cameraRight.y + c.cameraUp.z * c.cameraRight.z) < 1e-3); MUST(c.cameraNear > 0 && c.cameraFar > 1000 && c.cameraFOV > 0.3 && c.cameraFOV < 2.6 && c.cameraAspectRatio > 1);
    MUST(c.depthInverted == eTrue && c.cameraMotionIncluded == eTrue && c.motionVectors3D == eFalse && (c.reset == eTrue || c.reset == eFalse) && c.orthographicProjection == eFalse && c.motionVectorsDilated == eFalse && c.motionVectorsJittered == eFalse && c.minRelativeLinearDepthObjectSeparation == 40.f);
    return Result::eOk;
}
OUT Result slSetTagForFrame(const FrameToken& t, const ViewportHandle&, const ResourceTag* tags, uint32_t n, CommandBuffer* c)
{
    MUST((uint32_t)t == s_n && c);
    for (uint32_t i = 0; i < n; i++)
    {
        auto& g = tags[i]; auto& r = *g.resource; Shape(g, kStructVersion1); Shape(r, kStructVersion1);
        MUST(r.type == ResourceType::eTex2d && r.native && r.view && r.state == VK_IMAGE_LAYOUT_GENERAL && r.mipLevels == 1 && r.arrayLayers == 1 && r.width == g.extent.width && r.height == g.extent.height && !g.extent.top && !g.extent.left && r.nativeFormat && r.usage);
        MUST(g.type == kBufferTypeScalingOutputColor || (r.usage & VK_IMAGE_USAGE_SAMPLED_BIT)); MUST(g.lifecycle == (g.type <= kBufferTypeHUDLessColor ? eValidUntilPresent : eOnlyValidNow));
        s_tags.insert_or_assign(g.type, r);
    }
    return Result::eOk;
}
static Result Options(const ViewportHandle&, const DLSSOptions& o)
{ Shape(o, kStructVersion3); MUST(o.mode > DLSSMode::eOff && o.mode < DLSSMode::eCount && o.preExposure == 1 && o.exposureScale == 1 && o.colorBuffersHDR == eTrue && o.useAutoExposure == eFalse && o.alphaUpscalingEnabled == eFalse && o.dlaaPreset == DLSSPreset::eDefault); s_dlss = o; return Result::eOk; }
static Result Sizes(const DLSSOptions& o, DLSSOptimalSettings& s)
{
    Options(ViewportHandle(0u), o); Shape(s, kStructVersion1); float k = o.mode == DLSSMode::eDLAA ? 1 : o.mode == DLSSMode::eMaxQuality ? 1 / 1.5f : o.mode == DLSSMode::eBalanced ? 0.58f : 0.5f;
    s.optimalRenderWidth = lroundf(o.outputWidth * k); s.optimalRenderHeight = lroundf(o.outputHeight * k); s.renderWidthMin = o.outputWidth / 2; s.renderHeightMin = o.outputHeight / 2; s.renderWidthMax = o.outputWidth; s.renderHeightMax = o.outputHeight; return Result::eOk;
}
OUT Result slEvaluateFeature(Feature f, const FrameToken& t, const BaseStructure** in, uint32_t n, CommandBuffer* c)
{
    MUST(f == kFeatureDLSS && (uint32_t)t == s_n && n == 1 && in[0]->structType == ViewportHandle::s_structType && s_told == s_n);
    auto &a = s_tags.at(kBufferTypeScalingInputColor), &b = s_tags.at(kBufferTypeScalingOutputColor), &d = s_tags.at(kBufferTypeDepth), &m = s_tags.at(kBufferTypeMotionVectors), &e = s_tags.at(kBufferTypeExposure);
    MUST(b.width == s_dlss.outputWidth && b.height == s_dlss.outputHeight && a.width == d.width && a.height == d.height && m.width == a.width && m.height == a.height && e.width == 1 && e.height == 1); MUST(b.usage & VK_IMAGE_USAGE_STORAGE_BIT);
    MUST(d.nativeFormat == VK_FORMAT_D32_SFLOAT && a.nativeFormat == VK_FORMAT_R16G16B16A16_SFLOAT && b.nativeFormat == a.nativeFormat);
    // the drawn picture is not made to be copied from, so what is enlarged here is where things moved: enough to see that the pictures handed over are the right ones
    VkImageBlit blit{}; blit.srcSubresource = blit.dstSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 }; blit.srcOffsets[1] = { (int)m.width, (int)m.height, 1 }; blit.dstOffsets[1] = { (int)b.width, (int)b.height, 1 };
    ((PFN_vkCmdBlitImage)s_way(s_device, "vkCmdBlitImage"))((VkCommandBuffer)c, (VkImage)m.native, VK_IMAGE_LAYOUT_GENERAL, (VkImage)b.native, VK_IMAGE_LAYOUT_GENERAL, 1, &blit, VK_FILTER_NEAREST); s_runs++; return Result::eOk;
}
static Result Sleep(const FrameToken& t) { MUST((uint32_t)t == s_n); return Result::eOk; }
static Result Low(const ReflexOptions& o) { Shape(o, kStructVersion1); MUST(o.mode == ReflexMode::eLowLatency && !o.frameLimitUs && !o.useMarkersToOptimize && !o.virtualKey && !o.idThread); return Result::eOk; }
static Result Mark(PCLMarker m, const FrameToken& t) { MUST((uint32_t)t == s_n && (uint32_t)m <= 5); s_marks |= 1u << (uint32_t)m; if (m == PCLMarker::ePresentEnd) { s_shown += s_frames ? 2 : 1; if (s_frames) { MUST(s_tags.count(kBufferTypeHUDLessColor) && s_tags.count(kBufferTypeDepth) && s_told == s_n); static int once = fprintf(stderr, "STAND-IN: a made-up frame could follow this one\n"); } } return Result::eOk; }
static Result Made(const ViewportHandle&, const DLSSGOptions& o)
{ Shape(o, kStructVersion5); MUST(o.numFramesToGenerate == 1 && !(uint32_t)o.flags && !o.onErrorCallback && o.bReserved15 == eInvalid && o.enableUserInterfaceRecomposition == eFalse && o.dynamicTargetFrameRate == 0); s_frames = o.mode == DLSSGMode::eOn; if (s_frames) MUST(o.colorWidth && o.colorBufferFormat && o.numBackBuffers > 1 && o.mvecBufferFormat == VK_FORMAT_R32G32B32A32_SFLOAT && o.depthBufferFormat == VK_FORMAT_D32_SFLOAT && o.hudLessBufferFormat == VK_FORMAT_R8G8B8A8_UNORM); return Result::eOk; }
static Result State(const ViewportHandle&, DLSSGState& s, const DLSSGOptions*) { Shape(s, kStructVersion4); s.numFramesActuallyPresented = s_shown; s_shown = 0; s.numFramesToGenerateMax = 1; s.bIsDynamicMFGSupported = eFalse; return Result::eOk; }
OUT Result slGetFeatureFunction(Feature f, const char* name, void*& at)
{
    MUST(s_device); at = nullptr; auto is = [&](Feature g, const char* n, void* p) { if (f == g && !strcmp(n, name)) at = p; };
    is(kFeatureDLSS, "slDLSSSetOptions", (void*)Options); is(kFeatureDLSS, "slDLSSGetOptimalSettings", (void*)Sizes); is(kFeatureReflex, "slReflexSleep", (void*)Sleep); is(kFeatureReflex, "slReflexSetOptions", (void*)Low);
    is(kFeaturePCL, "slPCLSetMarker", (void*)Mark); is(kFeatureDLSS_G, "slDLSSGSetOptions", (void*)Made); is(kFeatureDLSS_G, "slDLSSGGetState", (void*)State); return at ? Result::eOk : Result::eErrorMissingInputParameter;
}
