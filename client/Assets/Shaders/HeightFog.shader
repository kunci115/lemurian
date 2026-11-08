// Height fog: a full-screen pass that thickens toward the ground and toward the horizon, so the coast has haze
// pooling in the valleys and over the water instead of the flat distance fade RenderSettings.fog gives.
// Driven through URP's FullScreenPassRendererFeature; the colours come in as shader globals from DayNight.
//
// The pass does NOT read the scene colour back: it alpha-blends the mist over the frame, which is the same
// lerp(colour, fog, fogAmount) but needs no colour copy (and the source-buffer fetch is unreliable under
// Render Graph here). Depth alone decides where the haze sits, so the sky is left to the skybox.
Shader "Lemurian/HeightFog"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "HeightFog"
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            ZTest Always ZWrite Off Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // Set per frame from C#: the horizon colour (already linear), its opacity cap, the density
            // (base mist, base height, height falloff, thin distance haze) and the sun for in-scatter.
            float4 _LemFogColor;
            float4 _LemFogParams;
            float4 _LemFogSunDir;

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float raw = SampleSceneDepth(uv);

                // No geometry behind the pixel: the skybox already carries the horizon gradient, so leave it alone
                // rather than wrapping the whole upper frame in mist.
                if (raw < 1e-4) return half4(0, 0, 0, 0);

                float3 wpos = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);
                float3 cam = _WorldSpaceCameraPos;
                float3 d = wpos - cam;
                // The sea plane is 1.6 km across; capping the ray keeps its far end from going opaque while still
                // letting the horizon dissolve.
                float dist = min(length(d), 420.0);

                // Optical depth of density(y) = D * exp(-(y - base) / falloff) along the ray: the closed form of
                // that integral, with the level-ray limit used when the two ends are at the same height.
                float k = max(1.0, _LemFogParams.z);
                float baseY = _LemFogParams.y;
                float eCam = exp(-max(0.0, cam.y - baseY) / k);
                float eEnd = exp(-max(0.0, wpos.y - baseY) / k);
                float dy = wpos.y - cam.y;
                float avg = abs(dy) < 0.5 ? 0.5 * (eCam + eEnd) : k * (eCam - eEnd) / dy;
                float od = _LemFogParams.x * max(0.0, avg) * dist + _LemFogParams.w * dist;

                half fog = (1.0 - exp(-max(0.0, od))) * _LemFogColor.a;

                // Looking into the sun scatters the mist warm, which is what sells dusk and dawn.
                half sunAmt = saturate(dot(normalize(d), _LemFogSunDir.xyz) * 0.5 + 0.5);
                half3 fc = _LemFogColor.rgb * lerp(1.0, 1.3, sunAmt * sunAmt * _LemFogSunDir.w);
                return half4(fc, saturate(fog));
            }
            ENDHLSL
        }
    }
}
