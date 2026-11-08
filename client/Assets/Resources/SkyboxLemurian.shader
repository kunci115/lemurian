// Lemurian sky: a three-colour gradient skybox with drifting cloud layers, stars and a sun/moon disc that sits
// exactly where the directional light points. Replaces Unity's procedural sky so the horizon can carry the zone's
// palette (warm dusk, cold night) instead of a single tint. All uniforms are driven at runtime by DayNight.
Shader "Skybox/LemurianSky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.20, 0.42, 0.72, 1)
        _Horizon ("Horizon", Color) = (0.66, 0.82, 0.88, 1)
        _Ground ("Ground", Color) = (0.34, 0.44, 0.46, 1)
        _SunDir ("Sun Direction", Vector) = (0.4, 0.8, 0.2, 0)
        _SunColor ("Sun Colour", Color) = (1.0, 0.93, 0.80, 1)
        _SunSize ("Sun Size", Range(0.0002, 0.02)) = 0.0035
        _MoonDir ("Moon Direction", Vector) = (-0.3, 0.6, -0.4, 0)
        _Night ("Night", Range(0, 1)) = 0
        _Clouds ("Clouds", Range(0, 1)) = 0.35
        _CloudTint ("Cloud Tint", Color) = (1, 1, 1, 1)
        _CloudDrift ("Cloud Drift", Vector) = (0, 0, 0, 0)
        _Exposure ("Exposure", Range(0, 4)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Zenith, _Horizon, _Ground, _SunColor, _CloudTint;
            float4 _SunDir, _MoonDir, _CloudDrift;
            float _SunSize, _Night, _Clouds, _Exposure;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = hash21(i), b = hash21(i + float2(1, 0));
                float c = hash21(i + float2(0, 1)), d = hash21(i + float2(1, 1));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            float fbm(float2 p)
            {
                float s = 0.0, a = 0.5;
                for (int i = 0; i < 5; i++) { s += vnoise(p) * a; p *= 2.03; a *= 0.5; }
                return s;
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float up = saturate(dir.y);

                // Gradient: horizon band, zenith above, a flat ground half below the horizon.
                float3 col = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, 0.55));
                col = lerp(col, _Ground.rgb, saturate(-dir.y * 3.0));

                // Clouds: two layers projected on a plane above the head so they stretch toward the horizon.
                float2 uv = dir.xz / (up + 0.18) * 0.55;
                float n1 = fbm(uv + _CloudDrift.xy);
                float n2 = fbm(uv * 1.9 + _CloudDrift.zw + 7.3);
                float cover = smoothstep(0.52, 0.78, n1 * 0.75 + n2 * 0.35);
                float band = smoothstep(0.015, 0.20, up) * (1.0 - smoothstep(0.85, 1.0, up) * 0.35);
                float3 cloud = lerp(_CloudTint.rgb, _Horizon.rgb, 0.35) * (0.85 + 0.15 * n2);
                col = lerp(col, cloud, cover * band * _Clouds);

                // Sun: broad halo plus a tight disc, in the direction the directional light comes from.
                float sd = saturate(dot(dir, normalize(_SunDir.xyz)));
                float halo = pow(sd, 24.0) * 0.35 + pow(sd, 5.0) * 0.10;
                float disc = smoothstep(1.0 - _SunSize, 1.0 - _SunSize * 0.55, sd);
                col += _SunColor.rgb * (halo * (1.0 - _Night) + disc * 2.2 * (1.0 - _Night));

                // Moon at night: a cold disc with a faint ring, no halo so it stays crisp.
                float md = saturate(dot(dir, normalize(_MoonDir.xyz)));
                float moon = smoothstep(0.9993, 0.9997, md);
                col += float3(0.75, 0.82, 1.0) * moon * 1.1 * _Night;
                col += float3(0.30, 0.38, 0.60) * pow(md, 80.0) * 0.35 * _Night;

                // Stars: sparse points hashed on a quantised direction, only in the dark and above the horizon.
                float3 sp = dir * 180.0;
                float3 cell = floor(sp);
                float h = hash21(cell.xz + cell.y * 37.0);
                float star = step(0.9975, h) * smoothstep(0.08, 0.3, up) * _Night;
                col += float3(1.0, 1.0, 0.94) * star * (0.6 + 0.4 * hash21(cell.yz + 3.1));

                return float4(col * _Exposure, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
