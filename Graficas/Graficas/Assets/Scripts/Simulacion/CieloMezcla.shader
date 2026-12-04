Shader "Skybox/CubemapMezcla"
{
    Properties
    {
        _TexA ("Cielo A", Cube) = "grey" {}
        _TexB ("Cielo B", Cube) = "grey" {}
        _TintA ("Tint A", Color) = (.5, .5, .5, .5)
        _TintB ("Tint B", Color) = (.5, .5, .5, .5)
        _ExposureA ("Exposure A", Range(0, 8)) = 1
        _ExposureB ("Exposure B", Range(0, 8)) = 1
        _RotationA ("Rotation A", Range(0, 360)) = 0
        _RotationB ("Rotation B", Range(0, 360)) = 0
        _Mezcla ("Mezcla", Range(0, 1)) = 0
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

            samplerCUBE _TexA;
            half4 _TexA_HDR;
            samplerCUBE _TexB;
            half4 _TexB_HDR;
            half4 _TintA, _TintB;
            half _ExposureA, _ExposureB, _Mezcla;
            float _RotationA, _RotationB;

            float3 Rotar(float3 v, float grados)
            {
                float s, c;
                sincos(grados * UNITY_PI / 180.0, s, c);
                float2x2 m = float2x2(c, -s, s, c);
                return float3(mul(m, v.xz), v.y).xzy;
            }

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 vertex : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half3 a = DecodeHDR(texCUBE(_TexA, Rotar(i.dir, -_RotationA)), _TexA_HDR) * _TintA.rgb * unity_ColorSpaceDouble.rgb * _ExposureA;
                half3 b = DecodeHDR(texCUBE(_TexB, Rotar(i.dir, -_RotationB)), _TexB_HDR) * _TintB.rgb * unity_ColorSpaceDouble.rgb * _ExposureB;
                return half4(lerp(a, b, _Mezcla), 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
