Shader "CosmicCargo/CabinetVertexColor" {
Properties { }
SubShader {
 Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
 Pass {
 Tags { "LightMode"="SRPDefaultUnlit" }
 Cull Off ZWrite Off Blend SrcAlpha OneMinusSrcAlpha
 HLSLPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
 struct Attributes { float4 positionOS:POSITION; float4 color:COLOR; };
 struct Varyings { float4 positionCS:SV_POSITION; float4 color:COLOR; };
 Varyings vert(Attributes input) { Varyings o; o.positionCS=TransformObjectToHClip(input.positionOS.xyz);o.color=input.color;return o; }
 half4 frag(Varyings input):SV_Target { return input.color; }
 ENDHLSL
 }
}
}
