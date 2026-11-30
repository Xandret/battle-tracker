// ═══════════ FieldMarks.shader — следы боя на земле (Г145): пыль, обломки древков, куски щитов ═══════════
// Рисунок — формулой в пикселе, без атласа: четырёхугольник несёт свои оси uv (−1…1) и вид в TEXCOORD1.x:
// 0 — клуб пыли (мягкое пятно с неровным краем), 1 — обломок древка (полоска с тёмным контуром и рваным концом),
// 2 — кусок щита (часть круга: обод, доски, рваный край слома). y — зерно 0…1, z — толщина контура в долях полудлины по u.
// Лежит в Resources, чтобы попасть в сборку игры без правки списка шейдеров в BuildGame.
// Цвет и прозрачность — из вершины (значения sRGB, как в остальных шейдерах игры; в линейном проекте переводим на выходе).
Shader "Journal/FieldMarks"
{
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            struct Attributes { float4 positionOS : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float4 p : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float4 p : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color; o.uv = v.uv; o.p = v.p;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 q = i.uv; float kind = i.p.x, seed = i.p.y;
                float3 col = i.color.rgb; float a = i.color.a;
                float r = length(q);
                float aaR = max(fwidth(r), 1e-4), aaY = max(fwidth(q.y), 1e-4);   // сглаживание края — по размеру пикселя
                if (kind < 0.5)
                {
                    // клуб пыли: плотнее к середине, край неровный
                    float ang = atan2(q.y, q.x);
                    float lump = 0.08 * sin(ang * 3 + seed * 6.28) + 0.05 * sin(ang * 5 + seed * 17.0);
                    a *= smoothstep(1.0, 0.25, r + lump);
                }
                else if (kind < 1.5)
                {
                    // обломок древка: полоска вдоль u; контур тёмный; правый конец обломан зубцами
                    float cut = 0.84 + 0.16 * step(0, sin(q.y * 4.0 + seed * 40.0));
                    a *= saturate((1 - abs(q.y)) / aaY) * step(q.x, cut);
                    if (abs(q.y) > 0.45 || abs(q.x) > 1 - i.p.z || q.x > cut - i.p.z) col *= 0.42;
                }
                else
                {
                    // кусок щита: круг, от которого слом отрезал часть; обод, доски, тёмная кромка слома
                    float na = seed * 6.2832; float2 n = float2(cos(na), sin(na)), tng = float2(-n.y, n.x);
                    float d = dot(q, n) + 0.14 * sin(dot(q, tng) * 9.0 + seed * 30.0) - (frac(seed * 7.13) - 0.5) * 0.7;
                    a *= saturate((1 - r) / aaR) * step(d, 0);
                    if (abs(frac(dot(q, tng) * 2.2 + seed) - 0.5) < 0.06) col *= 0.78;
                    if (r > 0.8 || d > -0.14) col *= 0.45;
                }
                #if !defined(UNITY_COLORSPACE_GAMMA)
                col = SRGBToLinear(saturate(col));
                #endif
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
