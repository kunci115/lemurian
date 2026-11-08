// Lacy surf: an opaque alpha-cut ribbon of foam along the shoreline. A cutout (not a translucent blend) keeps the foam
// readable over the sun's glare on calm water, where a white translucent sheet washes out to nothing.
Shader "Lemurian/SurfFoam"
{
    Properties
    {
        _MainTex ("Foam", 2D) = "white" {}
        _Color ("Tint", Color) = (0.97, 0.99, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
            CBUFFER_END

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * _Color;
                // The mesh's vertex alpha is how close the ground is to the waterline (1 at the line, 0 at the edge of
                // the band): near the shore more lace passes, out in the shallows only dense patches do. The threshold
                // floors above zero: letting it go negative at the line cut nothing and painted the whole 2 m cell
                // flat white, which read as snowfields once the project moved to Linear/HDR grading.
                half th = lerp(0.72h, 0.30h, saturate(i.color.a));
                clip(c.a - th);
                return half4(c.rgb, 1);
            }
            ENDHLSL
        }
    }
}
