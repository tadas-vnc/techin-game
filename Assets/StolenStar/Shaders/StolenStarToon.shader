// Unity port of the FG_Toon look from the living-room reference (living-room.blend):
// flat base colour, one hard light/shadow cut multiplied by a soft lavender shadow tint,
// a thin rim on the lit side, an optional glossy highlight band, and an inverted-hull
// outline in warm brown.
// Unlike the Blender original it responds to light colour and intensity, so the title's
// night mode and the lantern point lights keep working.
Shader "Stolen Star/Toon"
{
    Properties
    {
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        _ShadowTint ("Shadow Tint", Color) = (0.80, 0.81, 0.94, 1)
        _Threshold ("Light/Shadow Threshold", Range(0, 1)) = 0.22
        _Softness ("Edge Softness", Range(0.001, 0.5)) = 0.03
        _Rim ("Rim", Range(0, 1)) = 0
        _RimColor ("Rim Color", Color) = (1, 1, 1, 1)
        _Spec ("Spec", Range(0, 1)) = 0
        [HDR] _EmissionColor ("Emission", Color) = (0, 0, 0, 1)
        _MainLightScale ("Main Light Scale (0 = only point lights reach it)", Range(0, 1)) = 1
        _DepthFade ("Fade To Black By Vertex Red (bottomless pits)", Range(0, 1)) = 0

        [Header(Outline)]
        _OutlineColor ("Outline Color", Color) = (0.392, 0.298, 0.255, 1)
        _OutlineWidth ("Outline Width (px at 1080p)", Range(0, 6)) = 1.6
        _OutlineFadeStart ("Outline Fade Start (m)", Float) = 25
        _OutlineFadeEnd ("Outline Fade End (m)", Float) = 90
        [Toggle] _OutlineSmoothNormals ("Use baked smooth normals (UV4)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half4 _ShadowTint;
            half _Threshold;
            half _Softness;
            half _Rim;
            half4 _RimColor;
            half _Spec;
            half4 _EmissionColor;
            half _MainLightScale;
            half _DepthFade;
            half4 _OutlineColor;
            float _OutlineWidth;
            float _OutlineFadeStart;
            float _OutlineFadeEnd;
            float _OutlineSmoothNormals;
        CBUFFER_END

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        // Global: where a dark (low _MainLightScale) tunnel opens to daylight again. The sun comes back over the
        // stretch from _DaylightFrom to _DaylightTo, within _DaylightTo.w metres of the mouth (w = 0: off).
        float4 _DaylightFrom;
        float4 _DaylightTo;

        half SunReach(float3 positionWS)
        {
            if (_DaylightTo.w <= 0) return _MainLightScale;
            float3 ab = _DaylightTo.xyz - _DaylightFrom.xyz;
            float t = saturate(dot(positionWS - _DaylightFrom.xyz, ab) / max(dot(ab, ab), 1e-4));
            float near = 1 - smoothstep(_DaylightTo.w * .7, _DaylightTo.w, distance(positionWS, _DaylightTo.xyz));
            return lerp(_MainLightScale, 1, smoothstep(0, 1, t) * near);
        }
        ENDHLSL

        Pass
        {
            Name "ToonForward"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR; // r: how far down a pit (0 at its rim, 1 where it's gone black); only read with _DepthFade
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                float fogFactor : TEXCOORD3;
                float down : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.down = input.color.r;
                output.fogFactor = ComputeFogFactor(positions.positionCS.z);
                return output;
            }

            // One hard cut: 0 in shadow, 1 lit (FG_Toon's Map Range around Threshold +/- Softness).
            half Band(half value)
            {
                return smoothstep(_Threshold - _Softness, _Threshold + _Softness, value);
            }

            half3 ShadeLight(Light light, half3 normalWS, half3 viewWS, half3 albedo, half shadowFloor)
            {
                half nl = saturate(dot(normalWS, light.direction));
                half band = Band(nl * light.shadowAttenuation);
                half3 tone = lerp(_ShadowTint.rgb * shadowFloor, 1.0h, band);

                // Gloss highlight band (FG_Toon Map Range 0.78..0.82 over a glossy lobe).
                half3 h = SafeNormalize(light.direction + viewWS);
                half gloss = pow(saturate(dot(normalWS, h)), 48.0h);
                half spec = smoothstep(0.78h, 0.82h, gloss) * _Spec * band;

                return (albedo * tone + spec) * light.color;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                half3 albedo = texel.rgb * _BaseColor.rgb;
                half3 normalWS = normalize(input.normalWS);
                half3 viewWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                Light mainLight = GetMainLight(shadowCoord);
                mainLight.color *= SunReach(input.positionWS); // deep cave rock never sees the sun, wherever it's looked at from (but its mouth does)
                half3 color = ShadeLight(mainLight, normalWS, viewWS, albedo, 1.0h);

                // Rim on the lit side only (FG_Toon: facing 0.55..0.6 times the light band).
                half facing = 1.0h - saturate(dot(normalWS, viewWS));
                half rimMask = smoothstep(0.55h, 0.6h, facing)
                    * Band(saturate(dot(normalWS, mainLight.direction)) * mainLight.shadowAttenuation);
                color += _RimColor.rgb * mainLight.color * rimMask * _Rim;

                // Point lights (lanterns, windows): banded, warm pools, no shadow floor.
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.normalWS = normalWS;
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                uint lightCount = GetAdditionalLightsCount();
                #if USE_CLUSTER_LIGHT_LOOP
                UNITY_LOOP for (uint li = 0; li < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); li++)
                {
                    Light dirLight = GetAdditionalLight(li, input.positionWS, half4(1, 1, 1, 1));
                    color += ShadeLight(dirLight, normalWS, viewWS, albedo, 1.0h);
                }
                #endif
                LIGHT_LOOP_BEGIN(lightCount)
                    Light light = GetAdditionalLight(lightIndex, input.positionWS, half4(1, 1, 1, 1));
                    half nl = saturate(dot(normalWS, light.direction));
                    half reach = light.distanceAttenuation * light.shadowAttenuation;
                    // Three soft steps so a lantern pool reads as flat painted rings.
                    half pool = saturate(nl * 1.5h) * reach;
                    half stepped = 0.35h * smoothstep(0.02h, 0.05h, pool)
                        + 0.35h * smoothstep(0.12h, 0.16h, pool)
                        + 0.30h * smoothstep(0.35h, 0.42h, pool);
                    color += albedo * light.color * stepped * 0.35h;
                LIGHT_LOOP_END

                color += _EmissionColor.rgb;
                color = MixFog(color, input.fogFactor);
                half left = 1.0h - saturate(input.down) * _DepthFade; // (into the dark, whatever light reaches it)
                return half4(color * left * left, 1);
            }
            ENDHLSL
        }

        // Inverted hull outline, like the reference's Solidify + M_Outline.
        Pass
        {
            Name "ToonOutline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float3 smoothNormalOS : TEXCOORD3;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float fogFactor : TEXCOORD0;
                float down : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 normalOS = input.normalOS;
                if (_OutlineSmoothNormals > 0.5 && dot(input.smoothNormalOS, input.smoothNormalOS) > 0.01)
                    normalOS = input.smoothNormalOS;

                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(normalOS);
                float2 normalCS = mul((float3x3)UNITY_MATRIX_VP, normalWS).xy;
                float len = length(normalCS);
                normalCS = len > 1e-5 ? normalCS / len : float2(0, 0);

                // Constant pixel width that thins out with distance so far forest doesn't go muddy.
                float depth = positionCS.w;
                float fade = 1.0 - saturate((depth - _OutlineFadeStart) / max(_OutlineFadeEnd - _OutlineFadeStart, 0.01));
                float pixels = _OutlineWidth * (_ScreenParams.y / 1080.0) * fade;
                float2 offset = normalCS * pixels * 2.0 / _ScreenParams.xy;
                positionCS.xy += offset * positionCS.w;
                // Nudge back so it never z-fights the surface it outlines.
                #if UNITY_REVERSED_Z
                positionCS.z -= 0.00002 * positionCS.w;
                #else
                positionCS.z += 0.00002 * positionCS.w;
                #endif

                // (no outline: out past the far plane, which in a browser is at the other end of the depth range)
                #if UNITY_REVERSED_Z
                output.positionCS = pixels > 0.01 ? positionCS : float4(0, 0, -2, 1);
                #else
                output.positionCS = pixels > 0.01 ? positionCS : float4(0, 0, 2, 1);
                #endif
                output.fogFactor = ComputeFogFactor(positionCS.z);
                output.down = input.color.r;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 color = MixFog(_OutlineColor.rgb, input.fogFactor);
                half left = 1.0h - saturate(input.down) * _DepthFade;
                return half4(color * left * left, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }

            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 Vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }

            half Frag() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return half4(NormalizeNormalPerPixel(input.normalWS), 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
