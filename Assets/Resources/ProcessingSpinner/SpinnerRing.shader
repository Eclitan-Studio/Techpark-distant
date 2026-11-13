Shader "Techpark/ProcessingSpinnerRing"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _Alpha ("Alpha", Range(0,1)) = 1
        _ArcStart ("Arc Start", Float) = 0
        _ArcLength ("Arc Length", Range(0, 6.283185)) = 5.235988
        _InnerRadius ("Inner Radius", Range(0, 1)) = 0.66
        _OuterRadius ("Outer Radius", Range(0, 1)) = 0.92
        _Light ("Light Brightness", Range(0, 1)) = 0.9
        _Dark ("Dark Brightness", Range(0, 1)) = 0.6
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        ZTest LEqual

        Pass
        {
            Name "SpinnerRing"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            fixed4 _Color;
            float _Alpha;
            float _ArcStart;
            float _ArcLength;
            float _InnerRadius;
            float _OuterRadius;
            float _Light;
            float _Dark;

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = (i.uv - 0.5) * 2.0;
                float r = length(p);
                float aa = max(fwidth(r) * 1.5, 0.0005);

                // Anti-aliased annulus.
                float radial = smoothstep(_InnerRadius - aa, _InnerRadius + aa, r) *
                               (1.0 - smoothstep(_OuterRadius - aa, _OuterRadius + aa, r));
                if (radial <= 0.0) return fixed4(0.0, 0.0, 0.0, 0.0);

                float len = max(_ArcLength, 0.0001);
                float start = _ArcStart;
                float angle = atan2(p.y, p.x);
                float rel = angle - start;
                rel = rel - floor(rel / 6.28318530718) * 6.28318530718;

                float inArc = (rel <= len) ? 1.0 : 0.0;

                // Rounded caps at both ends of the variable-length arc.
                float mid = (_InnerRadius + _OuterRadius) * 0.5;
                float capR = (_OuterRadius - _InnerRadius) * 0.5;
                float2 cap0 = float2(cos(start), sin(start)) * mid;
                float2 cap1 = float2(cos(start + len), sin(start + len)) * mid;
                float mask0 = 1.0 - smoothstep(capR - aa, capR + aa, length(p - cap0));
                float mask1 = 1.0 - smoothstep(capR - aa, capR + aa, length(p - cap1));

                float mask = max(inArc, max(mask0, mask1));
                if (mask <= 0.0) return fixed4(0.0, 0.0, 0.0, 0.0);

                float progress = (inArc > 0.5)
                    ? saturate(rel / len)
                    : (mask1 >= mask0 ? 1.0 : 0.0);

                float brightness = lerp(_Light, _Dark, smoothstep(0.0, 1.0, progress));
                float alpha = radial * mask * _Alpha * _Color.a;
                if (alpha <= 0.001) return fixed4(0.0, 0.0, 0.0, 0.0);

                return fixed4(brightness.xxx * _Color.rgb, alpha);
            }
            ENDCG
        }
    }

    Fallback Off
}
