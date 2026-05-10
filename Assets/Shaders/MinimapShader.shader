Shader "UI/MinimapDarkYellow"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _ShadowColor ("Shadow Color", Color) = (0.04, 0.04, 0.08, 1)
        _DarkColor ("Dark Color", Color) = (0.15, 0.12, 0.08, 1)
        _MidColor ("Mid Color", Color) = (0.45, 0.32, 0.1, 1)
        _HighlightColor ("Highlight Color", Color) = (0.95, 0.75, 0.2, 1)
        _GlowColor ("Glow Color", Color) = (1.0, 0.95, 0.6, 1)
        _Brightness ("Brightness", Range(0,2)) = 1
        _Contrast ("Contrast", Range(0,2)) = 1.1
        _Radius ("Circle Radius", Range(0,0.5)) = 0.5
        _Softness ("Edge Softness", Range(0,0.1)) = 0.005
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _ShadowColor;
            fixed4 _DarkColor;
            fixed4 _MidColor;
            fixed4 _HighlightColor;
            fixed4 _GlowColor;
            float _Brightness;
            float _Contrast;
            float _Radius;
            float _Softness;

            v2f vert (appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }

            // Smooth 5-stop gradient based on luminance
            fixed3 gradient(float t)
            {
                // Stops at 0.0, 0.25, 0.5, 0.75, 1.0
                fixed3 c;
                if (t < 0.25)
                    c = lerp(_ShadowColor.rgb, _DarkColor.rgb, smoothstep(0.0, 0.25, t));
                else if (t < 0.5)
                    c = lerp(_DarkColor.rgb, _MidColor.rgb, smoothstep(0.25, 0.5, t));
                else if (t < 0.75)
                    c = lerp(_MidColor.rgb, _HighlightColor.rgb, smoothstep(0.5, 0.75, t));
                else
                    c = lerp(_HighlightColor.rgb, _GlowColor.rgb, smoothstep(0.75, 1.0, t));
                return c;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // Circular cutout
                float2 centered = i.uv - 0.5;
                float dist = length(centered);
                float circle = 1.0 - smoothstep(_Radius - _Softness, _Radius, dist);
                if (circle <= 0.0) discard;

                // Sample texture
                fixed4 col = tex2D(_MainTex, i.uv) * i.color;

                // Compute luminance
                float lum = dot(col.rgb, float3(0.299, 0.587, 0.114));

                // Brightness + contrast adjustment
                lum *= _Brightness;
                lum = (lum - 0.5) * _Contrast + 0.5;
                lum = saturate(lum);

                // Map luminance through the 5-color gradient
                fixed3 finalColor = gradient(lum);

                return fixed4(finalColor, col.a * circle);
            }
            ENDCG
        }
    }
}