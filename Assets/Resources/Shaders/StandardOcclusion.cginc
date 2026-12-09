// Shared body of StandardOcclusion / StandardSpecularOcclusion (2026-12-09).
// Stand-ins for Unity's Standard shaders that OcclusionControl swaps onto Standard
// materials while passthrough occlusion runs on a Quest 3 / 3S, so device bodies are
// hidden behind real hands / objects too. They read the Standard material properties
// as they are (_Color, _MainTex, _BumpMap, _EmissionColor/_EmissionMap, _Mode,
// _Cutoff, _SrcBlend/_DstBlend/_ZWrite), with no keywords: the blend mode comes from
// _Mode, emission from _SSUseEmission (set by OcclusionControl from the _EMISSION keyword).
// Lighting is a surface-shader Standard: close to, not identical with, the built-in one.

#pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
// Unity works out which Input fields a surface shader uses from one analysis compile with
// no keywords on, where the occlusion code is compiled out: worldPos then looked unused and
// was never filled in, so nothing was occluded. Pretend SOFT for that analysis only.
#if defined(SHADER_TARGET_SURFACE_ANALYSIS) && !defined(HARD_OCCLUSION) && !defined(SOFT_OCCLUSION)
#define SOFT_OCCLUSION 1
#endif
#include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/BiRP/EnvironmentOcclusionBiRP.cginc"

sampler2D _MainTex, _BumpMap, _EmissionMap;
fixed4 _Color;
half4 _EmissionColor;
half _Glossiness, _Mode, _Cutoff, _SSUseEmission, _BumpScale;
float _EnvironmentDepthBias;

struct Input {
	float2 uv_MainTex;
	float3 worldPos;
};

void SSStdBase (Input IN, inout fixed3 albedo, inout half alpha, inout half3 emission, inout fixed3 normal, inout half smooth) {
	fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
	if (_Mode == 1) clip(c.a - _Cutoff);
	albedo = c.rgb;
	if (_Mode == 3) albedo *= c.a; // Transparent: premultiplied, as Standard does
	alpha = _Mode >= 2 ? c.a : 1;
	normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
	emission = _SSUseEmission > .5 ? tex2D(_EmissionMap, IN.uv_MainTex).rgb * _EmissionColor.rgb : 0;
	smooth = _Glossiness;
}

void ssocclude (Input IN, SURFACE_OUTPUT o, inout fixed4 color) {
	if (_Mode < 2) color.a = 1; // opaque / cutout stay opaque in the eye buffer
	META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY_WORLDPOS(IN.worldPos, color, _EnvironmentDepthBias);
}
