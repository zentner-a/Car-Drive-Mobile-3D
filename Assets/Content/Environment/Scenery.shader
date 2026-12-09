Shader "Car Drive/Scenery"
{
	Properties
	{
		[HideInInspector] _NightFactor("Night", Range(0, 1)) = 0
		[HideInInspector] _EnvironmentAmbient("Ambient", Color) = (0.4, 0.4, 0.4, 1)
		[HideInInspector] _DetailFade("Fade small detail", Float) = 0
	}

	SubShader
	{
		Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
		Pass
		{
			Name "Scenery"
			Tags { "LightMode" = "UniversalForwardOnly" }

			HLSLPROGRAM
			#pragma vertex Vert
			#pragma fragment Frag
			#pragma multi_compile_fog
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
			#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
			#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

			CBUFFER_START(UnityPerMaterial)
				half4 _EnvironmentAmbient;
				half _NightFactor;
				half _DetailFade;
			CBUFFER_END

			struct Attributes
			{
				float4 positionOS : POSITION;
				half3 normalOS : NORMAL;
				half4 color : COLOR;
			};

			struct Varyings
			{
				float4 positionCS : SV_POSITION;
				half3 light : TEXCOORD0;
				half4 color : COLOR;
				half fog : TEXCOORD1;
				float viewDepth : TEXCOORD2;
			};

			Varyings Vert(Attributes input)
			{
				Varyings output;
				VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
				half3 normal = TransformObjectToWorldNormal(input.normalOS);
				Light sun = GetMainLight();
				half diffuse = saturate(dot(normal, sun.direction));
				output.positionCS = position.positionCS;
				output.viewDepth = -position.positionVS.z;
				output.color = input.color;
				#if !defined(UNITY_COLORSPACE_GAMMA)
					output.color.rgb = SRGBToLinear(output.color.rgb);
				#endif
				output.light = _EnvironmentAmbient.rgb + (0.16h + diffuse * 0.84h) * sun.color;
				output.fog = ComputeFogFactor(position.positionCS.z);
				return output;
			}

			half4 Frag(Varyings input) : SV_Target
			{
				if (_DetailFade > 0.5h && input.viewDepth > 250.0)
				{
					float threshold = frac(52.9829189 * frac(dot(floor(input.positionCS.xy), float2(0.06711056, 0.00583715))));
					clip(saturate((335.0 - input.viewDepth) / 85.0) - threshold);
				}
				half3 appearance = input.color.rgb * input.light;
				appearance += half3(1.0h, 0.63h, 0.30h) * (_NightFactor * input.color.a);
				return half4(MixFog(appearance, input.fog), 1.0h);
			}
			ENDHLSL
		}
	}
}
