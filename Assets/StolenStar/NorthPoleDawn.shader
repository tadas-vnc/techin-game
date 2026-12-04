Shader "Stolen Star/North Pole Dawn"
{
    Properties
    {
        _Horizon ("Horizon haze", Color) = (0.69, 0.78, 0.88, 1)
        _MidSky ("Twilight blue", Color) = (0.32, 0.45, 0.66, 1)
        _Zenith ("Night overhead", Color) = (0.11, 0.17, 0.34, 1)
        _Dawn ("Dawn blush", Color) = (0.95, 0.62, 0.57, 1)
        _Aurora ("Aurora green", Color) = (0.35, 0.87, 0.70, 1)
        _AuroraStrength ("Aurora strength", Range(0, 1)) = 0.58
        _StarStrength ("Star strength", Range(0, 1)) = 0.49
        _Bearing ("Sky rotation", Range(0, 360)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _Horizon, _MidSky, _Zenith, _Dawn, _Aurora;
            float _AuroraStrength, _StarStrength, _Bearing;

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 ray : TEXCOORD0;
            };

            Varyings Vert(float4 position : POSITION)
            {
                Varyings output;
                output.position = UnityObjectToClipPos(position);
                output.ray = position.xyz;
                return output;
            }

            float Hash(float2 p)
            {
                float3 q = frac(p.xyx * float3(0.1031, 0.11369, 0.13787));
                q += dot(q, q.yzx + 19.19);
                return frac((q.x + q.y) * q.z);
            }

            float Stars(float2 grid, float columns)
            {
                float2 id = floor(grid);
                // Wrap the star IDs across the sky's longitude seam.
                id.x = id.x - columns * floor(id.x / columns);
                float seed = Hash(id);
                float2 center = 0.5 + 0.54 * (float2(Hash(id + 71.4), Hash(id + 26.1)) - 0.5);
                float2 offset = frac(grid) - center;
                float radius = lerp(0.065, 0.19, seed);
                float aa = max(fwidth(grid.x), fwidth(grid.y));
                float shape = 1.0 - smoothstep(radius * 0.22, radius + min(aa, 0.15), length(offset));
                return shape * smoothstep(0.965, 1.0, seed) * (1.0 - smoothstep(0.3, 0.72, aa));
            }

            float Ribbon(float3 ray, float offset, float phase)
            {
                float lowerEdge = 0.19 + offset + 0.048 * sin(6.9 * ray.x + phase)
                    + 0.026 * sin(15.0 * ray.x - phase + 2.2 * ray.z);
                float heightAboveEdge = ray.y - lowerEdge;
                float curtain = smoothstep(-0.019, 0.008, heightAboveEdge)
                    * exp(-max(0, heightAboveEdge) * 22.0);
                float folds = 0.65 + 0.21 * sin(33.0 * ray.x + 3.0 * sin(8.0 * ray.x + phase))
                    + 0.1 * sin(69.0 * ray.x + phase);
                float arc = smoothstep(0.03, 0.72, -ray.z)
                    * (1.0 - smoothstep(0.58, 0.98, abs(ray.x + 0.14)));
                return curtain * folds * arc;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 ray = normalize(input.ray);
                float angle = radians(_Bearing);
                ray.xz = mul(float2x2(cos(angle), -sin(angle), sin(angle), cos(angle)), ray.xz);

                float altitude = max(ray.y, 0.0);
                float3 sky = lerp(_Horizon.rgb, _MidSky.rgb, smoothstep(0.0, 0.37, altitude));
                sky = lerp(sky, _Zenith.rgb, smoothstep(0.19, 0.9, altitude));
                float dawn = pow(saturate(dot(ray, normalize(float3(0.81, 0.03, -0.58)))), 3.0)
                    * exp(-altitude * 11.0);
                sky = lerp(sky, _Dawn.rgb, dawn * 0.44);

                float2 sphereUV = float2(atan2(ray.x, ray.z) / 6.2831853 + 0.5, asin(ray.y) / 3.1415927 + 0.5);
                float stars = Stars(sphereUV * float2(276.0, 138.0), 276.0)
                    + 0.65 * Stars(sphereUV * float2(143.0, 71.0) + float2(0.44, 19.2), 143.0);
                sky += float3(0.69, 0.83, 1.0) * stars * _StarStrength
                    * smoothstep(0.08, 0.46, altitude) * (1.0 - smoothstep(0.93, 1.0, altitude));

                float aurora = Ribbon(ray, 0.0, 0.48) + 0.47 * Ribbon(ray, 0.10, 2.4);
                sky += _Aurora.rgb * aurora * _AuroraStrength;
                return float4(sky, 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
