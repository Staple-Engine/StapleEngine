Type VertexFragment

ShaderDefines LIT HALF_LAMBERT

Variants TRANSPARENT, NORMALMAP

variant: TRANSPARENT Blend SrcAlpha OneMinusSrcAlpha

Begin Parameters

texture diffuseTexture = WHITE
variant: NORMALMAP texture normalTexture
color diffuseColor = #FFFFFFFF
float alphaThreshold = 0.25

End Parameters

Begin Common

[[vk::binding(StapleUniformBufferStart, StapleUniformBufferSet)]]
cbuffer Uniforms
{
	float4 diffuseColor;
	float alphaThreshold;
};

struct VertexOutput
{
	float4 position : SV_Position;
	float3 worldPosition;
	float3 worldNormal;
	float2 coords;
	float3 normal;
	
#ifdef NORMALMAP
	float3 tangent;
	float3 bitangent;
#endif

	float3 lightDiffuse;
	
	float fogCoordinate;

	uint instanceID;
};

End Common

Begin Vertex

struct Input
{
	float3 position : POSITION;
	float2 coords : TEXCOORD0;
	float3 normal : NORMAL;

#ifdef NORMALMAP
	float3 tangent : TANGENT;
	float3 bitangent : BITANGENT;
#endif

#ifdef SKINNING
	float4 indices : BLENDINDICES;
	float4 weights : BLENDWEIGHTS;
#endif

    uint baseInstance : SV_StartInstanceLocation;
    uint instanceID : SV_InstanceID;
	uint baseVertex : SV_StartVertexLocation;
	uint vertexID : SV_VertexID;
};

[[vk::binding(0, StapleSamplerStorageBufferSet)]]
cbuffer Textures
{
	Sampler2D normalTexture;
};

[shader("vertex")]
VertexOutput VertexMain(Input input)
{
	VertexOutput output;

	float4x4 model = StapleWorldMatrix(input.baseInstance, input.instanceID);
	float3 position = input.position;
	float3 normal = input.normal;

#ifdef SKINNING
	model = StapleGetSkinningMatrix(model, input.indices, input.weights);
	position += StapleGetBlendOffset(input.baseVertex + input.vertexID);
	normal = normalize(normal + StapleGetBlendNormalOffset(input.baseVertex + input.vertexID));
#endif

	float4x4 projectionViewWorld = ProjectionViewWorld(model);

	float4 vertexPosition = mul(projectionViewWorld, float4(position, 1.0));

	output.position = vertexPosition;

	output.worldPosition = mul(model, float4(position, 1.0)).xyz;

	output.fogCoordinate = StapleGatherFogCoordinate(output.worldPosition);

	output.coords = input.coords;
	output.normal = normal;

#ifdef NORMALMAP
	output.tangent = input.tangent;
	output.bitangent = input.bitangent;
#endif

	output.worldNormal = StapleLightNormal(normal, model);

	output.instanceID = input.instanceID;
	
	float3 lightDiffuse = float3(0, 0, 0);
	
	if(StapleShouldProcessVertexLights())
	{
#ifdef NORMALMAP
		float3 normal = StapleGetTangentNormal(output.worldNormal, output.tangent, output.bitangent, output.coords, normalTexture);
#else
		float3 normal = normalize(output.worldNormal);
#endif

		lightDiffuse = StapleProcessVertexLights(output.worldPosition, normal);
	}
	
	output.lightDiffuse = lightDiffuse;

	return output;
}
End Vertex

Begin Fragment

[[vk::binding(0, StapleSamplerStorageBufferSet)]]
cbuffer Textures
{
	Sampler2D diffuseTexture;
	Sampler2D normalTexture;
};

[shader("fragment")]
float4 FragmentMain(VertexOutput input) : SV_Target
{
	float4 diffuse = diffuseTexture.Sample(input.coords) * diffuseColor;

	if(renderQueue != RenderQueue::Opaque && diffuse.a < alphaThreshold)
	{
		discard;
	}

#ifdef NORMALMAP
	float3 normal = StapleGetTangentNormal(input.worldNormal, input.tangent, input.bitangent, input.coords, normalTexture);
#else
	float3 normal = normalize(input.worldNormal);
#endif

	float3 light = StapleProcessPixelLights(input.worldPosition, normal) + input.lightDiffuse;
	
	float3 final = light * diffuse.rgb;
	
	final = StapleApplyFog(input.fogCoordinate, final);
 
	return float4(final, diffuse.a);
}

End Fragment
