//TODO: Moonglint on Earth - ie. atmosphere reflections
//TODO: blueish halo on Earth - ie. Halo that hilights in blue, but slight so when viewed top down does not color whole planet

#ifndef CUSTOM_SPACE_SHADOWS_INCLUDED
#define CUSTOM_SPACE_SHADOWS_INCLUDED

//Shader cache warm-up for older DX11 drivers to not have a worker crash
#define MAX_LIGHTS 16
#define MAX_OCCLUDERS 16

// --- Global Memory Buffers (Passed via C# script) ---
// Support for up to 16 shadow-casting occluders
float4 _OccluderPositions[MAX_OCCLUDERS];
float _OccluderRadii[MAX_OCCLUDERS];
float _OccluderSoftness[MAX_OCCLUDERS];
float _OccluderCount;

// Support for up to 16 separate light/star sources
float4 _StarPositions[MAX_LIGHTS]; // xyz = Position, w = Range/Radius of influence
float4 _StarColors[MAX_LIGHTS]; // rgb = Color, a = Base Intensity
float _LightCount;

void CalculateMultiLightSpaceShading_float(
    float3 Position_World,
    float3 Normal_World,
    float Initial_Light,
    float StarAttenuation,
    float SelfShadowRange,
    float SelfShadowCutOff,
    out float3 FinalLightContribution)
{
    //Unity inserts the SHADERGRAPH_PREVIEW runtime when using shader editor so no #ifndef but #ifdef
#ifdef SHADERGRAPH_PREVIEW
    // Fast, single-light preview approximation so PreviewImporter never crashes
    float3 previewDir = normalize(float3(0.5, 0.5, -0.5));
    float NdotL = dot(normalize(Normal_World), previewDir);
    FinalLightContribution = float3(1.0, 1.0, 1.0) * smoothstep(SelfShadowRange, 0.15, NdotL);
    return;
#endif
    // Start with zero accumulated light
    float3 accumulatedLight = float3(Initial_Light, Initial_Light, Initial_Light);
    float3 normal = normalize(Normal_World);
    
    int totalLights = min(MAX_LIGHTS, (int) _LightCount);
    int totalOccluders = min(MAX_OCCLUDERS, (int) _OccluderCount);
    
    // LOOP 1: Process every light source individually
    [loop]
    for (int l = 0; l < totalLights; l++)
    {
        float3 starPos = _StarPositions[l].xyz;
        float starRange = _StarPositions[l].w;
        float3 starColor = _StarColors[l].rgb;
        float starIntensity = _StarColors[l].a;
        
        // Calculate vector and distance to this specific star
        float3 toLight = starPos - Position_World;
        float distanceToLight = length(toLight);
        float3 lightDir = toLight / max(0.001, distanceToLight); // Safe normalize
        
        // --- 1. Per-Light Self-Shadowing (Diffuse Terminator) ---
        // Smoothstep gives a soft planetary terminator edge instead of a harsh razor line
        float NdotL = dot(normal, lightDir);
        float selfShadow = smoothstep(SelfShadowRange, 0.15, NdotL); //Adjusted to allow user manipulate range of self-shadow toward the backside from the light source
        
        if (selfShadow <= SelfShadowCutOff)
        {
            continue;
        }
        
        // --- 2. Distance Attenuation ---
        float attenuation = 1.0 / max(1.0, distanceToLight * distanceToLight);
        float rangeFade = smoothstep(starRange, starRange * StarAttenuation, distanceToLight);
        attenuation *= rangeFade * starIntensity;
        
        if (attenuation <= 0.001)
        {
            continue;
        }
        
        // --- 3. Eclipse Shadow Attenuation from Occluders ---
        float eclipseShadow = 1.0;
        
        [loop]
        for (int o = 0; o < totalOccluders; o++)
        {
            float3 occluderCenter = _OccluderPositions[o].xyz;
            float radius = _OccluderRadii[o];
            float softness = _OccluderSoftness[o];
            
            float3 v = occluderCenter - Position_World;
            
            //Self-occlusion check
            if (length(v) <= radius * 1.02)
            {
                continue;
            }
            
            float projection = dot(v, lightDir);
            
            if (projection > 0.0 && projection < distanceToLight)
            {
                float3 closestPoint = Position_World + lightDir * projection;
                float distToCenter = distance(occluderCenter, closestPoint);
                
                float currentShadow = smoothstep(radius, radius + softness, distToCenter);
                eclipseShadow *= currentShadow;
            }
        }
        
        // Combine self-shadowing, distance falloff, and eclipse shadows
        accumulatedLight += starColor * (selfShadow * attenuation * eclipseShadow);
    }
    
    FinalLightContribution = accumulatedLight;
}

#endif // CUSTOM_SPACE_SHADOWS_INCLUDED
