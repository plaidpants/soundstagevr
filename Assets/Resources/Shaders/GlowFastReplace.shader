// SoundStage fast glow (2026-12-09): the replacement shader GlowFast's own camera renders
// with, keyed on "RenderType":
//  - the 7 glowing shaders have their own RenderType values ("SSGlow...", changed from
//    Transparent / Opaque; only Unity's depth-normals replacement reads RenderType, and
//    SoundStage doesn't use it): drawn with their own original pass, so the glow image has
//    exactly their emission;
//  - every other opaque object ("Opaque") is drawn black, writing depth: it hides the glow
//    behind it, like the original bloom (which only saw what was in front). Without this
//    the halos showed through devices;
//  - anything else (other transparent things) isn't drawn.
// Surface shaders: their generated forward pass ("FORWARD").
Shader "Hidden/SoundStage/GlowFastReplace" {
	SubShader {
		Tags { "RenderType"="Opaque" }
		Pass {
			ZWrite On // so glow behind this object is hidden
			ColorMask RGB
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_instancing
			#include "UnityCG.cginc"
			struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
			struct v2f { float4 pos : SV_POSITION; };
			v2f vert (appdata v) {
				v2f o;
				UNITY_SETUP_INSTANCE_ID(v);
				o.pos = UnityObjectToClipPos(v.vertex);
				return o;
			}
			half4 frag (v2f i) : SV_Target { return 0; }
			ENDCG
		}
	}
	SubShader { Tags { "RenderType"="SSGlowAdditive" "SSGlow"="Additive" } UsePass "Sonic Ether/Particles/Additive/GLOW" }
	SubShader { Tags { "RenderType"="SSGlowAdditiveReverseCull" "SSGlow"="AdditiveReverseCull" } UsePass "Sonic Ether/Particles/AdditiveReverseCull/GLOW" }
	SubShader { Tags { "RenderType"="SSGlowAdditiveText" "SSGlow"="AdditiveText" } UsePass "Sonic Ether/Particles/AdditiveText/GLOW" }
	SubShader { Tags { "RenderType"="SSGlowWaveScope" "SSGlow"="WaveScope" } UsePass "SoundStage/WaveScope/GLOW" }
	SubShader { Tags { "RenderType"="SSGlowWaveColumns" "SSGlow"="WaveColumns" } UsePass "SoundStage/WaveColumns/GLOW" }
	SubShader { Tags { "RenderType"="SSGlowEmissiveColumns" "SSGlow"="EmissiveColumns" } UsePass "SoundStage/EmissiveColumns/FORWARD" }
	SubShader { Tags { "RenderType"="SSGlowEmissiveTextured" "SSGlow"="EmissiveTextured" } UsePass "Sonic Ether/Emissive/Textured/FORWARD" }
	Fallback Off
}
