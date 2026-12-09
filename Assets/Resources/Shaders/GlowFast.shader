// SoundStage fast glow (2026-12-09): the blur and the final overlay for System/GlowFast.cs.
// Fullscreen triangles from the vertex id (no mesh, no matrices). The glow textures are
// plain 2D, one set per eye: they're rendered outside the headset's stereo rendering (a
// first try inside it broke the eye buffer). Only the overlay runs in the stereo pass, and
// picks _GlowL or _GlowR by the eye being drawn.
//   pass 0  down:  dual-filter downsample (5 taps), source -> half size
//   pass 1  up:    9-tap tent upsample of the smaller level + this level (_GlowBase)
//   pass 2  over:  the halo over the scene, blended like the bloom: glow + scene * (1 - k)
//   pass 3  over, passthrough: added, and the glow's brightness raises the alpha so it
//          shows over the camera image (like the bloom's preserveAlpha)
Shader "Hidden/SoundStage/GlowFast" {
	SubShader {
		Cull Off ZWrite Off ZTest Always

		CGINCLUDE
		#include "UnityCG.cginc"
		#pragma target 3.5

		sampler2D _GlowSrc, _GlowBase, _GlowL, _GlowR;
		float4 _GlowSrcTexel; // 1/width, 1/height, width, height of _GlowSrc
		float _GlowIntensity; // glow multiplier (the bloom strength / number of sizes)
		float _GlowAlpha;     // the bloom strength: how much the scene is dimmed under it

		struct appdata {
			uint vid : SV_VertexID;
			UNITY_VERTEX_INPUT_INSTANCE_ID
		};

		struct v2f {
			float4 pos : SV_POSITION;
			float2 uv : TEXCOORD0;
			UNITY_VERTEX_OUTPUT_STEREO
		};

		v2f vert (appdata v) {
			v2f o;
			UNITY_SETUP_INSTANCE_ID(v);
			UNITY_INITIALIZE_OUTPUT(v2f, o);
			UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
			float2 uv = float2((v.vid << 1) & 2, v.vid & 2); // (0,0) (2,0) (0,2): covers the screen
			o.pos = float4(uv * 2.0 - 1.0, 0.0, 1.0);
			o.uv = uv;
		#if UNITY_UV_STARTS_AT_TOP
			// (Vulkan: without this every pass flipped the image, so the sizes added
			// together came out mirrored - a ghost halo above the real one)
			o.uv.y = 1.0 - o.uv.y;
		#endif
			return o;
		}

		#define SRC(p) tex2D(_GlowSrc, (p)).rgb

		half4 fragDown (v2f i) : SV_Target {
			UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
			float2 t = _GlowSrcTexel.xy;
			half3 c = SRC(i.uv) * 4.0;
			c += SRC(i.uv - t);
			c += SRC(i.uv + t);
			c += SRC(i.uv + float2(t.x, -t.y));
			c += SRC(i.uv + float2(-t.x, t.y));
			return half4(c * 0.125, 0);
		}

		half4 fragUp (v2f i) : SV_Target {
			UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
			float4 d = _GlowSrcTexel.xyxy * float4(1, 1, -1, 0);
			half3 s = SRC(i.uv - d.xy);
			s += SRC(i.uv - d.wy) * 2.0;
			s += SRC(i.uv - d.zy);
			s += SRC(i.uv + d.zw) * 2.0;
			s += SRC(i.uv) * 4.0;
			s += SRC(i.uv + d.xw) * 2.0;
			s += SRC(i.uv + d.zy);
			s += SRC(i.uv + d.wy) * 2.0;
			s += SRC(i.uv + d.xy);
			s *= 0.0625;
			s += tex2D(_GlowBase, i.uv).rgb;
			return half4(s, 0);
		}

		// The glow camera renders upside down relative to the eye buffer (a plain camera
		// into a texture vs. the headset's stereo pass), so the overlay reads it flipped.
		half3 Glow (v2f i) {
			UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
			i.uv.y = 1.0 - i.uv.y;
			half3 g = tex2D(_GlowL, i.uv).rgb;
		#if defined(UNITY_STEREO_MULTIVIEW_ENABLED) || defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_SINGLE_PASS_STEREO)
			if (unity_StereoEyeIndex != 0) g = tex2D(_GlowR, i.uv).rgb;
		#endif
			return g * _GlowIntensity;
		}

		half4 fragOver (v2f i) : SV_Target {
			return half4(Glow(i), _GlowAlpha);
		}

		half4 fragOverPassthrough (v2f i) : SV_Target {
			half3 g = Glow(i);
			return half4(g, saturate(Luminance(g) * 2.0));
		}
		ENDCG

		Pass { // 0 down
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment fragDown
			ENDCG
		}
		Pass { // 1 up
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment fragUp
			ENDCG
		}
		Pass { // 2 over the scene
			Blend One OneMinusSrcAlpha
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment fragOver
			ENDCG
		}
		Pass { // 3 over passthrough
			Blend One One
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment fragOverPassthrough
			ENDCG
		}
	}
	Fallback Off
}
