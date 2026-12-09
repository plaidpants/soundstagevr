Shader "Hidden/SoundStage/StandardOcclusion" {
	// (see StandardOcclusion.cginc)
	Properties {
		_Color ("Color", Color) = (1,1,1,1)
		_MainTex ("Albedo", 2D) = "white" {}
		_Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
		_Glossiness ("Smoothness", Range(0,1)) = 0.5
		[Gamma] _Metallic ("Metallic", Range(0,1)) = 0.0
		_BumpScale ("Scale", Float) = 1.0
		[Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
		_EmissionColor ("Emission Color", Color) = (0,0,0)
		_EmissionMap ("Emission", 2D) = "white" {}
		[HideInInspector] _Mode ("__mode", Float) = 0.0
		[HideInInspector] _SrcBlend ("__src", Float) = 1.0
		[HideInInspector] _DstBlend ("__dst", Float) = 0.0
		[HideInInspector] _ZWrite ("__zw", Float) = 1.0
		[HideInInspector] _SSUseEmission ("__emission", Float) = 0.0
		_EnvironmentDepthBias ("Environment Depth Bias", Float) = 0.0
	}
	SubShader {
		Tags { "RenderType"="Opaque" "PerformanceChecks"="False" }
		LOD 300
		Blend [_SrcBlend] [_DstBlend]
		ZWrite [_ZWrite]

		CGPROGRAM
		#pragma surface surf Standard finalcolor:ssocclude keepalpha
		#pragma target 3.0
		#define SURFACE_OUTPUT SurfaceOutputStandard
		#include "StandardOcclusion.cginc"
		half _Metallic;

		void surf (Input IN, inout SurfaceOutputStandard o) {
			fixed3 a = 0; half al = 1; half3 e = 0; fixed3 n = fixed3(0, 0, 1); half s = 0;
			SSStdBase(IN, a, al, e, n, s);
			o.Albedo = a; o.Alpha = al; o.Emission = e; o.Normal = n; o.Smoothness = s;
			o.Metallic = _Metallic;
		}
		ENDCG
	}
	FallBack "Diffuse"
}
