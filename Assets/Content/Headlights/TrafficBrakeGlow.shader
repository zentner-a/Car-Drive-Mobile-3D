Shader "Car/Traffic Brake Glow"
{
	SubShader
	{
		Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
		Pass
		{
			Tags { "LightMode" = "SRPDefaultUnlit" }
			Blend One One
			ZWrite Off
			ZTest LEqual
			Cull Off

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

			struct Attributes
			{
				float3 positionOS : POSITION;
				float2 uv : TEXCOORD0;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				half2 uv : TEXCOORD0;
			};

			Varyings Vert(Attributes input)
			{
				Varyings output;
				output.positionCS = TransformObjectToHClip(input.positionOS);
				output.uv = input.uv * 2 - 1;
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				half mask = saturate(1 - dot(input.uv, input.uv));
				return half4(half3(0.82, 0.045, 0.008) * (mask * mask), 0);
			}
			ENDHLSL
		}
	}
}
