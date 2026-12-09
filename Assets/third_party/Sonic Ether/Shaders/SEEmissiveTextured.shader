Shader "Sonic Ether/Emissive/Textured" {
Properties {
	_EmissionColor ("Emission Color", Color) = (1,1,1,1)
	_DiffuseColor ("Diffuse Color", Color) = (1, 1, 1, 1)
	_MainTex ("Diffuse Texture", 2D) = "White" {}
	_Illum ("Emission Texture", 2D) = "white" {}
	_EmissionGain ("Emission Gain", Range(0, 1)) = 0.5
	_EmissionTextureContrast ("Emission Texture Contrast", Range(1, 3)) = 1.0
}

SubShader {
	Tags { "SSGlow"="EmissiveTextured" "RenderType"="SSGlowEmissiveTextured" }
	LOD 200
	
CGPROGRAM
#pragma surface surf Lambert vertex:ssglowvert finalcolor:ssocclude keepalpha
#pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
// Unity works out which Input fields a surface shader uses from one analysis compile with
// no keywords on, where the occlusion code is compiled out: worldPos then looked unused and
// was never filled in, so nothing was occluded. Pretend SOFT for that analysis only.
#if defined(SHADER_TARGET_SURFACE_ANALYSIS) && !defined(HARD_OCCLUSION) && !defined(SOFT_OCCLUSION)
#define SOFT_OCCLUSION 1
#endif
#include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/BiRP/EnvironmentOcclusionBiRP.cginc" // passthrough occlusion (2026-12-09, System/OcclusionControl.cs)
float _EnvironmentDepthBias;

sampler2D _MainTex;
sampler2D _Illum;
fixed4 _DiffuseColor;
fixed4 _EmissionColor;
float _EmissionGain;
float _SSEmissionOffset; // global, set by masterControl (log of brightness scale, 0 = unchanged)
float _EmissionTextureContrast;

struct Input {
	float ssGlowFade; // GlowFast fade (1 outside its glow camera)
	float3 worldPos;
	float2 uv_MainTex;
	float2 uv_Illum;
};

float _SSGlowFadeEnd; // GlowFast: > 0 only while its glow camera renders: halos fade out toward that distance

void ssglowvert (inout appdata_full v, out Input o) {
	UNITY_INITIALIZE_OUTPUT(Input, o);
	o.ssGlowFade = _SSGlowFadeEnd > 0 ? saturate((_SSGlowFadeEnd - length(UnityObjectToViewPos(v.vertex.xyz))) / (_SSGlowFadeEnd * 0.4)) : 1.0;
}

// passthrough occlusion: hidden where something real is in front
void ssocclude (Input IN, SurfaceOutput o, inout fixed4 color) {
	color.a = 1; // opaque as before (keepalpha is only so the occlusion can lower it)
	META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY_WORLDPOS(IN.worldPos, color, _EnvironmentDepthBias);
}

void surf (Input IN, inout SurfaceOutput o) {
	fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
	fixed4 c = tex * _DiffuseColor;
	o.Albedo = c.rgb;
	fixed3 emissTex = tex2D(_Illum, IN.uv_Illum).rgb;
	float emissL = max(max(emissTex.r, emissTex.g), emissTex.b);
	fixed3 emissN = emissTex / (emissL + 0.0001);
	emissL = pow(emissL, _EmissionTextureContrast);
	emissTex = emissN * emissL;
	
	o.Emission = _EmissionColor * emissTex * (exp(_EmissionGain * 10.0f + _SSEmissionOffset));
	o.Albedo *= IN.ssGlowFade;
	o.Emission *= IN.ssGlowFade;
	o.Alpha = c.a;
}
ENDCG
} 
FallBack "Self-Illumin/VertexLit"
}
