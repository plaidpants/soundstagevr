// Copyright 2017 Google LLC
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
//      http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// GPU bar display (added 2026-11) for the filter's spectrum display: same lighting and
// emission as "Sonic Ether/Emissive/Textured" (the display's previous shader), but the
// diffuse/emission mask is computed from a Nx1 RG8 column texture (R = bar height in
// rows) instead of a CPU-drawn 256x32 RGBA texture uploaded every other frame.
// A row is lit when row <= height (row 0 always lit), as the old texture did.

Shader "SoundStage/EmissiveColumns" {
Properties {
	_EmissionColor ("Emission Color", Color) = (1,1,1,1)
	_DiffuseColor ("Diffuse Color", Color) = (1, 1, 1, 1)
	_MainTex ("Columns (RG8)", 2D) = "black" {}
	_EmissionGain ("Emission Gain", Range(0, 1)) = 0.5
	_Columns ("Columns", Float) = 256
	_Rows ("Rows", Float) = 32
	_Active ("Active", Float) = 1
}

SubShader {
	Tags { "SSGlow"="EmissiveColumns" "RenderType"="SSGlowEmissiveColumns" }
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
#pragma target 3.0

sampler2D _MainTex;
half4 _DiffuseColor;
half4 _EmissionColor;
float _EmissionGain;
float _SSEmissionOffset; // global, set by masterControl (log of brightness scale, 0 = unchanged)
float _Columns;
float _Rows;
float _Active; // 0 = display off (all black, like the old cleared texture)

struct Input {
	float ssGlowFade; // GlowFast fade (1 outside its glow camera)
	float3 worldPos;
	float2 uv_MainTex;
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
	float column = floor(frac(IN.uv_MainTex.x) * _Columns);
	float h = floor(tex2Dlod(_MainTex, float4((column + 0.5) / _Columns, 0.5, 0, 0)).r * 255.0 + 0.5);
	float row = floor(frac(IN.uv_MainTex.y) * _Rows);
	half mask = (row <= h ? 1.0 : 0.0) * _Active;
	o.Albedo = mask * _DiffuseColor.rgb;
	o.Emission = _EmissionColor.rgb * mask * (exp(_EmissionGain * 10.0f + _SSEmissionOffset));
	o.Albedo *= IN.ssGlowFade;
	o.Emission *= IN.ssGlowFade;
	o.Alpha = _DiffuseColor.a;
}
ENDCG
}
FallBack "Self-Illumin/VertexLit"
}
