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

// GPU oscilloscope (added 2026-11). Replaces the CPU-drawn 512x64 RGBA texture that
// waveViz uploaded every frame (128 KB per oscillator) with a 512x1 R8 texture of
// column heights (512 bytes). Draws exactly what ProcessWaveTexture drew: in each
// column a vertical segment from the previous column's height to this column's height,
// on a 64-row grid, scrolled so the newest sample is on the right.
// Output and blending match "Sonic Ether/Particles/Additive" (the display's previous
// shader), so brightness and bloom glow are unchanged.

Shader "SoundStage/WaveScope" {
Properties {
	_TintColor ("Tint Color", Color) = (0.5,0.5,0.5,0.5)
	_EmissionGain ("Emission Gain", Range(0, 1)) = 0.3
	_MaxBright ("Max line brightness (keeps hue)", Float) = 1.5
	_LineColor ("Line Color", Color) = (1,1,1,1)
	_BGColor ("Background Color", Color) = (0,0,0,1)
	_WaveTex ("Wave Heights (R8)", 2D) = "black" {}
	_Head ("Write head (0-1)", Float) = 0
	_Columns ("Columns", Float) = 512
	_Rows ("Rows", Float) = 64
	_NoWrap ("First column has no previous one (a sweep, not a ring)", Float) = 0
}

SubShader {
	Tags { "SSGlow"="WaveScope" "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="SSGlowWaveScope" }
	Blend One One // was SrcAlpha One; alpha folded into rgb in frag (see below)
	ColorMask RGB // never writes alpha: with passthrough the eye buffer's alpha is what shows the real room
	Cull Off Lighting Off ZWrite Off

	Pass {
		Name "GLOW" // (GlowFast draws this pass by name: Resources/Shaders/GlowFastReplace)
		CGPROGRAM
		#pragma vertex vert
		#pragma fragment frag
		#include "UnityCG.cginc"
		#pragma multi_compile _ HARD_OCCLUSION SOFT_OCCLUSION
		#include "Packages/com.meta.xr.sdk.core/Shaders/EnvironmentDepth/BiRP/EnvironmentOcclusionBiRP.cginc" // passthrough occlusion (2026-12-09, System/OcclusionControl.cs)
		float _EnvironmentDepthBias;
		float _SSGlowFadeEnd; // GlowFast: > 0 only while its glow camera renders: halos fade out toward that distance

		sampler2D _WaveTex;
		half4 _TintColor;
		half4 _LineColor;
		half4 _BGColor;
		float _EmissionGain;
		float _MaxBright;
		float _SSEmissionOffset; // global, set by masterControl (log of brightness scale, 0 = unchanged)
		float _Head;
		float _Columns;
		float _Rows;
		float _NoWrap;

		struct appdata_t {
			float4 vertex : POSITION;
			half4 color : COLOR;
			float2 texcoord : TEXCOORD0;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct v2f {
			float4 vertex : SV_POSITION;
			half4 color : COLOR;
			float2 uv : TEXCOORD0;
			UNITY_VERTEX_OUTPUT_STEREO
			META_DEPTH_VERTEX_OUTPUT(1)
		};

		v2f vert (appdata_t v) {
			v2f o;
			UNITY_SETUP_INSTANCE_ID(v);
			UNITY_INITIALIZE_OUTPUT(v2f, o);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
			o.vertex = UnityObjectToClipPos(v.vertex);
			META_DEPTH_INITIALIZE_VERTEX_OUTPUT(o, v.vertex);
			o.color = v.color;
			if (_SSGlowFadeEnd > 0) o.color *= saturate((_SSGlowFadeEnd - length(UnityObjectToViewPos(v.vertex.xyz))) / (_SSGlowFadeEnd * 0.4)); // (from 60% of it to 0 at it)
			o.uv = v.texcoord;
			return o;
		}

		// height (0..rows-1) stored per column as a byte
		float heightAt(float column) {
			float u = (column + 0.5) / _Columns;          // wraps via Repeat
			return floor(tex2Dlod(_WaveTex, float4(u, 0.5, 0, 0)).r * 255.0 + 0.5);
		}

		half4 frag (v2f i) : SV_Target {
			UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
			float u = frac(i.uv.x + _Head);                // same scroll the old texture offset did
			float column = floor(u * _Columns);
			float h1 = heightAt(column);
			float h0 = (_NoWrap > 0.5 && column < 0.5) ? h1 : heightAt(column - 1.0); // the Scope (scopeViz): no segment back from the last column
			float row = floor(i.uv.y * _Rows);
			bool lit = row >= min(h0, h1) && row <= max(h0, h1);
			half4 tex = lit ? _LineColor : _BGColor;
			tex.a = 1;
			// The output alpha is often > 1 (2 * tint.a * exp(gain*5)). With Blend SrcAlpha One
			// a float (HDR) target uses it unclamped as the blend factor, which is how the PC
			// build gets its bright, saturated glow; Quest renders to an 8-bit target where the
			// factor clamps to 1 (2-3x dimmer, washed out). Multiply it in here instead.
			half4 glowOut = 2.0f * i.color * _TintColor * tex * (exp(_EmissionGain * 5.0f + _SSEmissionOffset));
			glowOut.rgb *= glowOut.a;
			// Keep the line colour: these materials push the line ~10-20x past white, so every
			// channel clipped and all lines came out white (the looper's orange recording
			// colour was invisible). Cap the brightest channel at _MaxBright: hue survives and
			// the bloom still gets values above 1 to glow from.
			half peak = max(max(glowOut.r, glowOut.g), glowOut.b);
			glowOut.rgb *= min(1.0, _MaxBright / max(peak, 1e-4));
			{ half4 occOut = glowOut; META_DEPTH_OCCLUDE_OUTPUT_PREMULTIPLY(i, occOut, _EnvironmentDepthBias); return occOut; }
		}
		ENDCG
	}
}
}
