using Staple.Internal;
using Staple.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Staple;

/// <summary>
/// 3D data container (Mesh)
/// </summary>
public sealed partial class Mesh : IGuidAsset
{
    public struct StandardVertex
    {
        public Vector3 position;
        public Vector2 uv;
        public Vector3 normal;
        public Vector3 tangent;
        public Vector3 bitangent;
        public Color color;
    }

    public static readonly Lazy<VertexLayout> StandardVertexLayout = new(() => VertexLayoutBuilder.CreateNew()
        .Add(VertexAttribute.Position, VertexAttributeType.Float3)
        .Add(VertexAttribute.TexCoord0, VertexAttributeType.Float2)
        .Add(VertexAttribute.Normal, VertexAttributeType.Float3)
        .Add(VertexAttribute.Tangent, VertexAttributeType.Float3)
        .Add(VertexAttribute.Bitangent, VertexAttributeType.Float3)
        .Add(VertexAttribute.Color0, VertexAttributeType.Float4)
        .Build());

    /// <summary>
    /// Gets the quad default mesh, and generates it if it's not built yet.
    /// </summary>
    public static Mesh Quad
    {
        get
        {
            if (_quad != null)
            {
                return _quad;
            }

            var builder = new CubicMeshBuilder();

            builder.QuadVertices(Vector3.Zero, 1);
            builder.CubeTexture(new(0, 1, 0, 1));
            builder.CubeFaces();

            _quad = builder.BuildMesh(true);

            _quad.colors = Enumerable.Repeat(Color.White, _quad.vertices.Length).ToArray();

            GenerateTangents(_quad.vertices.AsSpan(), _quad.uv.AsSpan(), _quad.normals.AsSpan(), _quad.indices.AsSpan(),
                out _quad.tangents, out _quad.bitangents);

            _quad.Guid.Guid = "Internal/Quad";

            _quad.UpdateBounds();

            _quad.AddSubmesh(0, 0, _quad.IndicesInternal.Length);

            return _quad;
        }
    }

    /// <summary>
    /// Gets the cube default mesh, and generates it if it's not built yet.
    /// </summary>
    public static Mesh Cube
    {
        get
        {
            if (_cube != null)
            {
                return _cube;
            }

            var builder = new CubicMeshBuilder();

            foreach (var direction in Enum.GetValues<CubicMeshBuilder.Direction>())
            {
                builder.CubeVertices(Vector3.Zero, 1, direction);
                builder.CubeTexture(new RectFloat(0, 1, 0, 1));
                builder.CubeFaces();
            }

            _cube = builder.BuildMesh(true);

            _cube.colors = Enumerable.Repeat(Color.White, _cube.vertices.Length).ToArray();

            GenerateTangents(_cube.vertices.AsSpan(), _cube.uv.AsSpan(), _cube.normals.AsSpan(), _cube.indices.AsSpan(),
                out _cube.tangents, out _cube.bitangents);

            _cube.Guid.Guid = "Internal/Cube";

            _cube.UpdateBounds();

            _cube.AddSubmesh(0, 0, _cube.IndicesInternal.Length);

            return _cube;
        }
    }

    /// <summary>
    /// Gets the sphere default mesh, and generates it if it's not built yet.
    /// </summary>
    public static Mesh Sphere
    {
        get
        {
            if (_sphere != null)
            {
                return _sphere;
            }

            _sphere = GenerateSphere(36, 18, 0.5f, false);

            _sphere.colors = [.. Enumerable.Repeat(Color.White, _sphere.vertices.Length)];

            GenerateTangents(_sphere.vertices.AsSpan(), _sphere.uv.AsSpan(), _sphere.normals.AsSpan(), _sphere.indices.AsSpan(),
                out _sphere.tangents, out _sphere.bitangents);

            _sphere.Guid.Guid = "Internal/Sphere";

            _sphere.UpdateBounds();

            _sphere.AddSubmesh(0, 0, _sphere.IndicesInternal.Length);

            return _sphere;
        }
    }

    /// <summary>
    /// Gets the plane default mesh, and generates it if it's not built yet.
    /// </summary>
    public static Mesh Plane
    {
        get
        {
            if (_plane != null)
            {
                return _plane;
            }

            _plane = GeneratePlane(10, false);

            _plane.colors = [.. Enumerable.Repeat(Color.White, _plane.vertices.Length)];

            GenerateTangents(_plane.vertices.AsSpan(), _plane.uv.AsSpan(), _plane.normals.AsSpan(), _plane.indices.AsSpan(),
                out _plane.tangents, out _plane.bitangents);

            _plane.Guid.Guid = "Internal/Plane";

            _plane.UpdateBounds();

            _plane.AddSubmesh(0, 0, _plane.IndicesInternal.Length);

            return _plane;
        }
    }

    /// <summary>
    /// Whether this mesh is readable by the CPU
    /// </summary>
    public readonly bool isReadable = true;

    /// <summary>
    /// Whether this mesh is writable
    /// </summary>
    public readonly bool isWritable = true;

    /// <summary>
    /// The bounds of the mesh
    /// </summary>
    public AABB bounds { get; internal set; }

    /// <summary>
    /// The format of the indices for this mesh
    /// </summary>
    public MeshIndexFormat IndexFormat
    {
        get => indexFormat;

        set
        {
            if (!isWritable)
            {
                return;
            }

            changed = true;

            indexFormat = value;

            indices = [];
        }
    }

    /// <summary>
    /// The mesh's primitive type
    /// </summary>
    public MeshTopology MeshTopology
    {
        get => meshTopology;

        set
        {
            if(!isWritable)
            {
                return;
            }

            changed = true;

            meshTopology = value;
        }
    }

    /// <summary>
    /// Sets or gets the current vertices.
    /// Getting depends on isReadable.
    /// Note: When setting, if the vertice count is different than previous, it'll reset all other vertex data fields.
    /// </summary>
    public Vector3[] Vertices
    {
        get
        {
            if(!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return VerticesInternal ?? [];
        }

        set
        {
            if(!isWritable || meshDataBlob != null)
            {
                return;
            }

            var needsReset = vertices == null || vertices.Length != value.Length;

            vertices = value;
            changed = true;

            if (!needsReset)
            {
                return;
            }
            
            normals = null;
            tangents = null;
            bitangents = null;
            colors = null;
            colors2 = null;
            colors3 = null;
            colors4 = null;
            uv = null;
            uv2 = null;
            uv3 = null;
            uv4 = null;
            uv5 = null;
            uv6 = null;
            uv7 = null;
            uv8 = null;
            indices = null;
        }
    }

    /// <summary>
    /// Sets or gets the current normals.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector3[] Normals
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return NormalsInternal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            normals = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current tangents.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector3[] Tangents
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return TangentsInternal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            tangents = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current bitangents.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector3[] Bitangents
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return BitangentsInternal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            bitangents = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current colors.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Color[] Colors
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return ColorsInternal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            colors = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current colors.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Color[] Colors2
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return Colors2Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            colors2 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current colors.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Color[] Colors3
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return Colors3Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            colors3 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current colors.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Color[] Colors4
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return Colors4Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            colors4 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 1.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UVInternal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 2.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV2
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UV2Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv2 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 3.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV3
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UV3Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv3 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 4.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV4
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UV4Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv4 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 5.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV5
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UV5Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv5 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 7.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV6
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UV6Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv6 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 7.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV7
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UV7Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv7 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the current UVs for channel 8.
    /// Getting depends on isReadable.
    /// Note: When setting, must have the same size as the current vertices.
    /// </summary>
    public Vector2[] UV8
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return UV8Internal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            uv8 = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the bone indices for the mesh.
    /// Getting depends on isReadable.
    /// </summary>
    public Vector4[] BoneIndices
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return BoneIndicesInternal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            boneIndices = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the bone weights for the mesh.
    /// Getting depends on isReadable.
    /// </summary>
    public Vector4[] BoneWeights
    {
        get
        {
            if (!isReadable || meshDataBlob != null)
            {
                return [];
            }

            return BoneWeightsInternal ?? [];
        }

        set
        {
            if (!isWritable || meshDataBlob != null)
            {
                return;
            }

            if (value == null || value.Length == 0 || value.Length != (vertices?.Length ?? 0))
            {
                throw new ArgumentException("Array length should match vertices length");
            }

            boneWeights = value;
            changed = true;
        }
    }

    /// <summary>
    /// Sets or gets the geometry indices for the mesh.
    /// Getting depends on isReadable.
    /// </summary>
    public int[] Indices
    {
        get
        {
            if (!isReadable)
            {
                return [];
            }

            return IndicesInternal ?? [];
        }

        set
        {
            if (!isWritable)
            {
                return;
            }

            indices = value;
            changed = true;
        }
    }

    /// <summary>
    /// Total amount of vertices
    /// </summary>
    public int VertexCount
    {
        get
        {
            if(meshDataBlob != null && meshDataVertexLayout != null)
            {
                return meshDataBlob.Length / meshDataVertexLayout.Stride;
            }

            return VerticesInternal?.Length ?? 0;
        }
    }

    /// <summary>
    /// Total amount of indices
    /// </summary>
    public int IndexCount
    {
        get
        {
            return IndicesInternal?.Length ?? 0;
        }
    }

    /// <summary>
    /// Gets the mesh components for this mesh
    /// </summary>
    /// <remarks>Doesn't work if you use <see cref="SetMeshData(Span{byte}, VertexLayout)"/> or
    /// <see cref="SetMeshData{T}(Span{T}, VertexLayout)"/> unless the mesh comes from a mesh asset</remarks>
    public MeshAssetComponent Components
    {
        get
        {
            if(MeshAssetMesh != null)
            {
                return MeshAssetMesh.components;
            }

            var result = MeshAssetComponent.None;

            if ((UV?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV1;
            }

            if ((UV2?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV2;
            }

            if ((UV3?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV3;
            }

            if ((UV4?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV4;
            }

            if ((UV5?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV5;
            }

            if ((UV6?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV6;
            }

            if ((UV7?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV7;
            }

            if ((UV8?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.UV8;
            }

            if ((normals?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.Normal;
            }

            if ((tangents?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.Tangent;
            }

            if ((bitangents?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.Bitangent;
            }

            if ((colors?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.Color1;
            }

            if ((colors2?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.Color2;
            }

            if ((colors3?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.Color3;
            }

            if ((colors4?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.Color4;
            }

            if ((boneIndices?.Length ?? 0) > 0 || (boneWeights?.Length ?? 0) > 0)
            {
                result |= MeshAssetComponent.BoneIndicesWeights;
            }

            return result;
        }
    }

    public GuidHasher Guid { get; } = new();

    public static object Create(string guid) => ResourceManager.instance.LoadMesh(guid);

    public Mesh()
    {
        ResourceManager.instance.userCreatedMeshes.Add(new(this));
    }

    /// <summary>
    /// Clears all data in this mesh
    /// </summary>
    public void Clear()
    {
        vertices = null;
        normals = null;
        colors = null;
        colors2 = null;
        colors3 = null;
        colors4 = null;
        uv = null;
        uv2 = null;
        uv3 = null;
        uv4 = null;
        uv5 = null;
        uv6 = null;
        uv7 = null;
        uv8 = null;
        indices = null;
        tangents = null;
        bitangents = null;
        boneIndices = null;
        boneWeights = null;
        meshAsset = null;
        meshAssetIndex = 0;
        meshDataBlob = null;
        meshDataVertexLayout = null;

        submeshes.Clear();

        changed = true;

        vertexBuffer?.Destroy();
        indexBuffer?.Destroy();

        vertexBuffer = null;
        indexBuffer = null;
    }

    /// <summary>
    /// Sets the mesh data for this mesh all at once. Useful if you have your data formatted through a struct.
    /// </summary>
    /// <param name="meshData">The mesh data as bytes</param>
    /// <param name="vertexLayout">The vertex layout</param>
    /// <remarks>If the vertex buffer is valid and is dynamic, this will immediately update the vertex buffer</remarks>
    public void SetMeshData(Span<byte> meshData, VertexLayout vertexLayout)
    {
        if(vertexLayout == null)
        {
            throw new Exception("Vertex Layout is null");
        }

        if(meshData.Length % vertexLayout.Stride != 0)
        {
            throw new Exception($"Mesh Data Blob has misaligned data (has {meshData.Length} bytes, should be multiples of {vertexLayout.Stride})");
        }

        meshDataBlob = meshData.ToArray();
        meshDataVertexLayout = vertexLayout;

        if(vertexBuffer is { Disposed: false } && isDynamic)
        {
            vertexBuffer.Update(meshDataBlob);
        }
        else
        {
            changed = true;
        }
    }

    /// <summary>
    /// Sets the mesh data for this mesh all at once. Useful if you have your data formatted through a struct.
    /// </summary>
    /// <param name="meshData">The mesh data vertex elements</param>
    /// <param name="vertexLayout">The vertex layout</param>
    /// <remarks>If the vertex buffer is valid and is dynamic, this will immediately update the vertex buffer</remarks>
    public void SetMeshData<T>(Span<T> meshData, VertexLayout vertexLayout) where T : unmanaged
    {
        if (vertexLayout == null)
        {
            throw new Exception("Vertex Layout is null");
        }

        var size = Marshal.SizeOf<T>();

        if(size != vertexLayout.Stride)
        {
            throw new Exception($"Mesh Data element size does not equal vertex layout size (has: {size}, needs: {vertexLayout.Stride})");
        }

        var buffer = new byte[meshData.Length * size];

        unsafe
        {
            fixed(void *ptr = buffer)
            {
                meshData.CopyTo(new Span<T>(ptr, meshData.Length));
            }
        }

        meshDataBlob = buffer;

        meshDataVertexLayout = vertexLayout;

        if (vertexBuffer is { Disposed: false } && isDynamic)
        {
            vertexBuffer.Update(meshDataBlob);
        }
        else
        {
            changed = true;
        }
    }

    /// <summary>
    /// Uploads the mesh data to the GPU
    /// </summary>
    internal void UploadMeshData()
    {
        if (!changed &&
            (IsStaticMesh || 
            ((vertexBuffer?.Disposed == false) || (indexBuffer?.Disposed == false))))
        {
            return;
        }

        changed = false;

        if(IsStaticMesh)
        {
            UpdateStaticMeshData();

            return;
        }

        vertexBuffer?.Destroy();
        indexBuffer?.Destroy();

        vertexBuffer = null;
        indexBuffer = null;

        var vertices = VerticesInternal;
        var indices = IndicesInternal;

        if (meshDataBlob == null && (vertices == null || vertices.Length == 0))
        {
            throw new InvalidOperationException($"Mesh has no vertices");
        }

        if (indices == null || indices.Length == 0)
        {
            throw new InvalidOperationException($"Mesh has no indices");
        }

        switch(meshTopology)
        {
            case MeshTopology.Triangles:

                if(indices.Length % 3 != 0)
                {
                    throw new InvalidOperationException($"Triangle mesh doesn't have the right amount of indices. Has: {indices.Length}. Should be a multiple of 3");
                }

                break;

            case MeshTopology.TriangleStrip:

                if(indices.Length < 3)
                {
                    throw new InvalidOperationException($"Triangle Strip mesh doesn't have the right amount of indices. Has: {indices.Length}. Should have at least 3");
                }

                break;

            case MeshTopology.Lines:

                if (indices.Length % 2 != 0)
                {
                    throw new InvalidOperationException($"Line mesh doesn't have the right amount of indices. Has: {indices.Length}. Should be a multiple of 2");
                }

                break;

            case MeshTopology.LineStrip:

                if (indices.Length < 2)
                {
                    throw new InvalidOperationException($"Line Strip mesh doesn't have the right amount of indices. Has: {indices.Length}. Should have at least 2");
                }

                break;
        }

        var layout = meshDataVertexLayout ?? GetVertexLayout(this);

        if(layout == null)
        {
            Log.Error($"Failed to get vertex layout for this mesh!", LogTag);

            return;
        }

        if(meshDataBlob != null && meshDataBlob.Length % layout.Stride != 0)
        {
            Log.Error($"Mesh Data Blob has misaligned data (has {meshDataBlob.Length} bytes, should be multiples of {layout.Stride})", LogTag);

            return;
        }

        var vertexBlob = meshDataBlob ?? MakeVertexDataBlob(layout);

        if(vertexBlob == null)
        {
            return;
        }

        vertexBuffer = VertexBuffer.Create(vertexBlob, layout);

        if(vertexBuffer == null)
        {
            return;
        }

        switch (indexFormat)
        {
            case MeshIndexFormat.UInt16:

                {
                    var data = new ushort[indices.Length];

                    for (var i = 0; i < indices.Length; i++)
                    {
                        if (indices[i] >= ushort.MaxValue)
                        {
                            throw new InvalidOperationException($"[{LogTag}] Invalid value {indices[i]} for 16-bit indices");
                        }

                        data[i] = (ushort)indices[i];
                    }

                    indexBuffer = IndexBuffer.Create(data);
                }

                break;

            case MeshIndexFormat.UInt32:

                {
                    var data = new uint[indices.Length];

                    for (var i = 0; i < indices.Length; i++)
                    {
                        data[i] = (uint)indices[i];
                    }

                    indexBuffer = IndexBuffer.Create(data);
                }

                break;
        }

        if (indexBuffer != null)
        {
            return;
        }
        
        vertexBuffer?.Destroy();
        vertexBuffer = null;
    }

    /// <summary>
    /// Updates the estimated bounds of the mesh by calculating an AABB
    /// </summary>
    public void UpdateBounds()
    {
        bounds = AABB.CreateFromPoints(VerticesInternal);
    }

    /// <summary>
    /// Marks a mesh as dynamic (can be modified)
    /// </summary>
    public void MarkDynamic()
    {
        isDynamic = true;

        changed = true;

        vertexBuffer?.Destroy();
        indexBuffer?.Destroy();

        vertexBuffer = null;
        indexBuffer = null;
    }

    /// <summary>
    /// Adds a submesh to the mesh. By default a mesh has no submeshes and will be rendered as a whole
    /// </summary>
    /// <param name="startVertex">The start index of the vertices</param>
    /// <param name="startIndex">The start index of the indices</param>
    /// <param name="indexCount">The amount of indices to render</param>
    public void AddSubmesh(int startVertex, int startIndex, int indexCount)
    {
        if(startVertex < 0 ||
            startVertex > Vertices.Length ||
            startIndex < 0 || startIndex + indexCount > Indices.Length)
        {
            return;
        }

        submeshes.Add(new()
        {
            startVertex = startVertex,
            startIndex = startIndex,
            indexCount = indexCount,
        });
    }

    /// <summary>
    /// Generates normals for a list of vertices
    /// </summary>
    /// <param name="positions">The vertex positions</param>
    /// <param name="indices">The vertex indices</param>
    /// <param name="smooth">Whether to generate smooth normals. Note that this can be a slow process.</param>
    /// <remarks>Positions are expected to be triangles</remarks>
    /// <returns>An array of normals. Might be empty if the indices aren't a multiple of 3.</returns>
    public static Vector3[] GenerateNormals(ReadOnlySpan<Vector3> positions, ReadOnlySpan<ushort> indices, bool smooth = false)
    {
        if(indices.Length % 3 != 0)
        {
            return [];
        }

        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] >= positions.Length)
            {
                return [];
            }
        }

        var normals = new Vector3[positions.Length];

        for (var i = 0; i < indices.Length; i += 3)
        {
            var p0 = positions[indices[i]];
            var p1 = positions[indices[i + 1]];
            var p2 = positions[indices[i + 2]];

            var normal = (p1 - p0).Cross(p2 - p0);

            normals[indices[i]] += normal;
            normals[indices[i + 1]] += normal;
            normals[indices[i + 2]] += normal;
        }

        if (smooth)
        {
            var uniquePositions = new Dictionary<Vector3, List<int>>();
            var handled = new Dictionary<Vector3, Vector3>();

            for (var i = 0; i < positions.Length; i++)
            {
                var p = positions[i];

                if (!uniquePositions.TryGetValue(p, out var list))
                {
                    list = [];

                    uniquePositions.Add(p, list);
                }

                list.Add(i);
            }

            foreach (var p in uniquePositions)
            {
                var n = Vector3.Zero;

                foreach (var index in p.Value)
                {
                    n += normals[index];
                }

                handled.Add(p.Key, n);
            }

            for (var i = 0; i < positions.Length; i++)
            {
                if (handled.TryGetValue(positions[i], out var n))
                {
                    normals[i] = n;
                }
            }
        }

        for (var i = 0; i < normals.Length; i++)
        {
            normals[i] = normals[i].Normalized;
        }

        return normals;
    }

    /// <summary>
    /// Generates normals for a list of vertices
    /// </summary>
    /// <param name="positions">The vertex positions</param>
    /// <param name="indices">The vertex indices</param>
    /// <param name="smooth">Whether to generate smooth normals. Note that this can be a slow process.</param>
    /// <remarks>Positions are expected to be triangles</remarks>
    /// <returns>An array of normals. Might be empty if the indices aren't a multiple of 3.</returns>
    public static Vector3[] GenerateNormals(ReadOnlySpan<Vector3> positions, ReadOnlySpan<int> indices, bool smooth = false)
    {
        if (indices.Length % 3 != 0)
        {
            return [];
        }

        for (var i = 0; i < indices.Length; i++)
        {
            if (indices[i] < 0 ||
                indices[i] >= positions.Length)
            {
                return [];
            }
        }

        var normals = new Vector3[positions.Length];

        for (var i = 0; i < indices.Length; i += 3)
        {
            var p0 = positions[indices[i]];
            var p1 = positions[indices[i + 1]];
            var p2 = positions[indices[i + 2]];

            var normal = (p1 - p0).Cross(p2 - p0);

            normals[indices[i]] += normal;
            normals[indices[i + 1]] += normal;
            normals[indices[i + 2]] += normal;
        }

        if (smooth)
        {
            var uniquePositions = new Dictionary<Vector3, List<int>>();
            var handled = new Dictionary<Vector3, Vector3>();

            for (var i = 0; i < positions.Length; i++)
            {
                var p = positions[i];

                if (!uniquePositions.TryGetValue(p, out var list))
                {
                    list = [];

                    uniquePositions.Add(p, list);
                }

                list.Add(i);
            }

            foreach (var p in uniquePositions)
            {
                var n = Vector3.Zero;

                foreach (var index in p.Value)
                {
                    n += normals[index];
                }

                handled.Add(p.Key, n);
            }

            for (var i = 0; i < positions.Length; i++)
            {
                if (handled.TryGetValue(positions[i], out var n))
                {
                    normals[i] = n;
                }
            }
        }

        for (var i = 0; i < positions.Length; i++)
        {
            normals[i] = normals[i].Normalized;
        }

        return normals;
    }

    /// <summary>
    /// Generates tangents and bitangents from a few components
    /// </summary>
    /// <param name="positions">The vertex positions</param>
    /// <param name="UVs">The vertex UVs</param>
    /// <param name="normals">The vertex normals</param>
    /// <param name="indices">The vertex indices</param>
    /// <param name="outTangents">The generated tangents</param>
    /// <param name="outBitangents">The generated bitangents</param>
    /// <remarks>Requires the data to be for triangle primitives</remarks>
    public static void GenerateTangents(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector2> UVs,
        ReadOnlySpan<Vector3> normals, ReadOnlySpan<ushort> indices, out Vector3[] outTangents, out Vector3[] outBitangents)
    {
        if(positions.Length != UVs.Length ||
            positions.Length != normals.Length ||
            indices.Length % 3 != 0)
        {
            outTangents = null;
            outBitangents = null;

            return;
        }

        var tangents = new Vector3[positions.Length];
        var bitangents = new Vector3[positions.Length];

        outTangents = new Vector3[positions.Length];
        outBitangents = new Vector3[positions.Length];

        for (var i = 0; i < indices.Length; i += 3)
        {
            var vertexIndices = (indices[i], indices[i + 1], indices[i + 2]);

            var vectors = (positions[vertexIndices.Item1],
                positions[vertexIndices.Item2],
                positions[vertexIndices.Item3]);

            var uvs = (UVs[vertexIndices.Item1],
                UVs[vertexIndices.Item2],
                UVs[vertexIndices.Item3]);

            var edge1 = vectors.Item2 - vectors.Item1;
            var edge2 = vectors.Item3 - vectors.Item1;

            var uvDelta1 = uvs.Item2 - uvs.Item1;
            var uvDelta2 = uvs.Item3 - uvs.Item1;

            var f = 1.0f / (uvDelta1.X * uvDelta2.Y - uvDelta2.X * uvDelta1.Y);

            var tangent = Vector3.Normalize(f * (uvDelta2.Y * edge1 - uvDelta1.Y * edge2));
            var bitangent = Vector3.Normalize(f * (-uvDelta2.X * edge1 + uvDelta1.X * edge2));

            tangents[vertexIndices.Item1] += tangent;
            tangents[vertexIndices.Item2] += tangent;
            tangents[vertexIndices.Item3] += tangent;

            bitangents[vertexIndices.Item1] += bitangent;
            bitangents[vertexIndices.Item2] += bitangent;
            bitangents[vertexIndices.Item3] += bitangent;
        }

        for (var i = 0; i < positions.Length; i++)
        {
            var normal = normals[i];
            var t = Vector3.Normalize(tangents[i]);
            var b = Vector3.Normalize(bitangents[i]);

            var tangent = Vector3.Normalize(t - normal * Vector3.Dot(normal, t));

            var bitangent = Vector3.Cross(normal, Vector3.Normalize(tangent));

            if (Vector3.Dot(bitangent, b) < 0)
            {
                bitangent = -bitangent;
            }

            outTangents[i] = tangent;
            outBitangents[i] = bitangent;
        }
    }

    /// <summary>
    /// Generates tangents and bitangents from a few components
    /// </summary>
    /// <param name="positions">The vertex positions</param>
    /// <param name="UVs">The vertex UVs</param>
    /// <param name="normals">The vertex normals</param>
    /// <param name="indices">The vertex indices</param>
    /// <param name="outTangents">The generated tangents</param>
    /// <param name="outBitangents">The generated bitangents</param>
    /// <remarks>Requires the data to be for triangle primitives</remarks>
    public static void GenerateTangents(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector2> UVs,
        ReadOnlySpan<Vector3> normals, ReadOnlySpan<int> indices, out Vector3[] outTangents, out Vector3[] outBitangents)
    {
        if (positions.Length != UVs.Length ||
            positions.Length != normals.Length ||
            indices.Length % 3 != 0)
        {
            outTangents = null;
            outBitangents = null;

            return;
        }

        var tangents = new Vector3[positions.Length];
        var bitangents = new Vector3[positions.Length];

        outTangents = new Vector3[positions.Length];
        outBitangents = new Vector3[positions.Length];

        for (var i = 0; i < indices.Length; i += 3)
        {
            var vertexIndices = (indices[i], indices[i + 1], indices[i + 2]);

            var vectors = (positions[vertexIndices.Item1],
                positions[vertexIndices.Item2],
                positions[vertexIndices.Item3]);

            var uvs = (UVs[vertexIndices.Item1],
                UVs[vertexIndices.Item2],
                UVs[vertexIndices.Item3]);

            var edge1 = vectors.Item2 - vectors.Item1;
            var edge2 = vectors.Item3 - vectors.Item1;

            var uvDelta1 = uvs.Item2 - uvs.Item1;
            var uvDelta2 = uvs.Item3 - uvs.Item1;

            var f = 1.0f / (uvDelta1.X * uvDelta2.Y - uvDelta2.X * uvDelta1.Y);

            var tangent = Vector3.Normalize(f * (uvDelta2.Y * edge1 - uvDelta1.Y * edge2));
            var bitangent = Vector3.Normalize(f * (-uvDelta2.X * edge1 + uvDelta1.X * edge2));

            tangents[vertexIndices.Item1] += tangent;
            tangents[vertexIndices.Item2] += tangent;
            tangents[vertexIndices.Item3] += tangent;

            bitangents[vertexIndices.Item1] += bitangent;
            bitangents[vertexIndices.Item2] += bitangent;
            bitangents[vertexIndices.Item3] += bitangent;
        }

        for (var i = 0; i < positions.Length; i++)
        {
            var normal = normals[i];
            var t = Vector3.Normalize(tangents[i]);
            var b = Vector3.Normalize(bitangents[i]);

            var tangent = Vector3.Normalize(t - normal * Vector3.Dot(normal, t));

            var bitangent = Vector3.Cross(normal, Vector3.Normalize(tangent));

            if (Vector3.Dot(bitangent, b) < 0)
            {
                bitangent = -bitangent;
            }

            outTangents[i] = tangent;
            outBitangents[i] = bitangent;
        }
    }

    /// <summary>
    /// Creates an instance of a specific mesh. This will only create an object with the mesh itself.
    /// </summary>
    /// <param name="name">The new entity name</param>
    /// <param name="mesh">The mesh to instantiate</param>
    /// <param name="parentEntity">The parent entity</param>
    /// <param name="options">Instancing options</param>
    /// <returns>The new entity</returns>
    public static Entity InstanceMesh(string name, Mesh mesh, Entity parentEntity = default, MeshInstanceOptions options = MeshInstanceOptions.None)
    {
        if(mesh is null)
        {
            return default;
        }

        Transform parent = null;

        if (parentEntity.IsValid)
        {
            parent = parentEntity.GetComponent<Transform>();
        }

        var meshEntity = Entity.Create(name, out Transform meshTransform, out CullingVolume _);

        meshTransform.SetParent(parent);

        if (!options.HasFlag(MeshInstanceOptions.DontAdjust) &&
            mesh.meshAsset?.AdjustmentTransform is MeshAdjustmentTransform adjustment)
        {
            var adjustmentEntity = Entity.Create("StapleAdjustment", out Transform adjustmentTransform);

            adjustmentTransform.SetParent(parent);

            adjustmentTransform.LocalPosition = adjustment.position.ToVector3();
            adjustmentTransform.LocalRotation = adjustment.rotation.ToQuaternion();
            adjustmentTransform.LocalScale = adjustment.scale.ToVector3();

            adjustmentTransform.SetParent(meshTransform);

            meshTransform = adjustmentTransform;
        }

        var outMaterials = mesh.meshAsset != null ? mesh.meshAsset.Meshes[mesh.meshAssetIndex].submeshes
            .Select(x => ResourceManager.instance.LoadMaterial(x.materialGuid)).ToList() :
            [ResourceManager.instance.LoadMaterial(AssetDatabase.GetAssetGuid(AssetSerialization.StandardMaterialPath))];

        if (mesh.HasBoneIndices && mesh.meshAsset != null && !options.HasFlag(MeshInstanceOptions.MakeUnskinned))
        {
            meshEntity.AddComponent<SkinnedMeshInstance>();

            var skinnedRenderer = meshEntity.AddComponent<SkinnedMeshRenderer>();

            skinnedRenderer.mesh = mesh;
            skinnedRenderer.materials = outMaterials;
        }
        else
        {
            var meshRenderer = meshTransform.Entity.AddComponent<MeshRenderer>();

            meshRenderer.mesh = mesh;
            meshRenderer.materials = outMaterials;

            if(mesh.meshAsset?.meshResource?.generateColliders ?? false)
            {
                var meshCollider = meshEntity.AddComponent<MeshCollider3D>();

                meshCollider.mesh = mesh;

                var body = meshEntity.AddComponent<RigidBody3D>();

                body.motionType = BodyMotionType.Static;
            }
        }

        return meshEntity;
    }

    /// <summary>
    /// Create an instance of one or more meshes from an asset
    /// </summary>
    /// <param name="name">The new entity name</param>
    /// <param name="asset">The mesh asset</param>
    /// <param name="parentEntity">The parent entity</param>
    /// <param name="options">Instancing options</param>
    /// <returns>The new entity</returns>
    public static Entity InstanceMesh(string name, MeshAsset asset, Entity parentEntity = default, MeshInstanceOptions options = MeshInstanceOptions.None)
    {
        if(asset is null)
        {
            return default;
        }

        Transform parent = null;

        if (parentEntity.IsValid)
        {
            parent = parentEntity.GetComponent<Transform>();
        }

        var baseEntity = Entity.Create(name, out Transform baseTransform);

        baseTransform.SetParent(parent);

        if (!options.HasFlag(MeshInstanceOptions.DontAdjust) &&
            asset.AdjustmentTransform is MeshAdjustmentTransform adjustment)
        {
            var adjustmentEntity = Entity.Create("StapleAdjustment", out Transform adjustmentTransform);

            adjustmentTransform.SetParent(parent);

            adjustmentTransform.LocalPosition = adjustment.position.ToVector3();
            adjustmentTransform.LocalRotation = adjustment.rotation.ToQuaternion();
            adjustmentTransform.LocalScale = adjustment.scale.ToVector3();

            adjustmentTransform.SetParent(baseTransform);

            baseTransform = adjustmentTransform;
        }

        if(asset.BoneCount > 0)
        {
            baseEntity.AddComponent<SkinnedMeshInstance>();
        }

        Transform stapleRootNodeTransform = null;

        if ((asset.Nodes?.Length ?? 0) > 0)
        {
            var parents = new Transform[asset.Nodes.Length];

            for (var i = 0; i < asset.Nodes.Length; i++)
            {
                var node = asset.Nodes[i];

                var nodeParent = Entity.Create(node.name, out Transform nodeTransform);

                if(i == 0 && node.name == "StapleRoot")
                {
                    stapleRootNodeTransform = nodeTransform;
                }

                parents[i] = nodeTransform;

                var parentIndex = node.parent?.index ?? -1;

                var nodeTarget = parentIndex >= 0 ? parents[parentIndex] : (i > 0 && stapleRootNodeTransform != null ?
                    stapleRootNodeTransform : baseTransform);

                nodeTransform.SetParent(nodeTarget);

                nodeTransform.LocalPosition = node.Position;
                nodeTransform.LocalRotation = node.Rotation;
                nodeTransform.LocalScale = node.Scale;

                foreach (var index in node.meshIndices)
                {
                    if (index < 0 || index >= asset.Meshes.Length)
                    {
                        continue;
                    }

                    var mesh = asset.Meshes[index];

                    var meshEntity = Entity.Create(mesh.name, out Transform meshTransform);

                    var isSkinned = mesh.bones.Length > 0;

                    meshTransform.SetParent(isSkinned && !options.HasFlag(MeshInstanceOptions.MakeUnskinned) ? baseTransform : nodeTransform);

                    var outMesh = ResourceManager.instance.LoadMesh($"{asset.Guid}:{index}");
                    var outMaterials = mesh.submeshes.Select(x => ResourceManager.instance.LoadMaterial(x.materialGuid)).ToList();

                    if (outMesh == null)
                    {
                        continue;
                    }
                    
                    if (isSkinned && !options.HasFlag(MeshInstanceOptions.MakeUnskinned))
                    {
                        var skinnedRenderer = meshEntity.AddComponent<SkinnedMeshRenderer>();

                        skinnedRenderer.mesh = outMesh;
                        skinnedRenderer.materials = outMaterials;
                    }
                    else
                    {
                        var meshRenderer = meshEntity.AddComponent<MeshRenderer>();

                        meshRenderer.mesh = outMesh;
                        meshRenderer.materials = outMaterials;

                        if (outMesh.meshAsset?.meshResource?.generateColliders ?? false)
                        {
                            var meshCollider = meshEntity.AddComponent<MeshCollider3D>();

                            meshCollider.mesh = outMesh;

                            var body = meshEntity.AddComponent<RigidBody3D>();

                            body.motionType = BodyMotionType.Static;
                        }
                    }
                }
            }
        }
        else if ((asset.Meshes?.Length ?? 0) > 0)
        {
            if(asset.Meshes.Length == 1)
            {
                var mesh = asset.Meshes[0];

                var isSkinned = mesh.bones.Length > 0;

                var outMesh = ResourceManager.instance.LoadMesh(asset.Guid.Guid);
                var outMaterials = mesh.submeshes.Select(x => ResourceManager.instance.LoadMaterial(x.materialGuid)).ToList();

                if (outMesh == null)
                {
                    return baseEntity;
                }

                if (isSkinned && !options.HasFlag(MeshInstanceOptions.MakeUnskinned))
                {
                    var skinnedRenderer = baseEntity.AddComponent<SkinnedMeshRenderer>();

                    skinnedRenderer.mesh = outMesh;
                    skinnedRenderer.materials = outMaterials;
                }
                else
                {
                    var meshRenderer = baseEntity.AddComponent<MeshRenderer>();

                    meshRenderer.mesh = outMesh;
                    meshRenderer.materials = outMaterials;

                    if (outMesh.meshAsset?.meshResource?.generateColliders ?? false)
                    {
                        var meshCollider = baseEntity.AddComponent<MeshCollider3D>();

                        meshCollider.mesh = outMesh;

                        var body = baseEntity.AddComponent<RigidBody3D>();

                        body.motionType = BodyMotionType.Static;
                    }
                }
            }
            else
            {
                for (var i = 0; i < asset.Meshes.Length; i++)
                {
                    var mesh = asset.Meshes[i];

                    var meshEntity = Entity.Create(mesh.name, out Transform meshTransform);

                    var isSkinned = mesh.bones.Length > 0;

                    meshTransform.SetParent(baseTransform);

                    var outMesh = ResourceManager.instance.LoadMesh($"{asset.Guid}:{i}");
                    var outMaterials = mesh.submeshes.Select(x => ResourceManager.instance.LoadMaterial(x.materialGuid)).ToList();

                    if (outMesh == null)
                    {
                        continue;
                    }

                    if (isSkinned && !options.HasFlag(MeshInstanceOptions.MakeUnskinned))
                    {
                        var skinnedRenderer = meshEntity.AddComponent<SkinnedMeshRenderer>();

                        skinnedRenderer.mesh = outMesh;
                        skinnedRenderer.materials = outMaterials;
                    }
                    else
                    {
                        var meshRenderer = meshEntity.AddComponent<MeshRenderer>();

                        meshRenderer.mesh = outMesh;
                        meshRenderer.materials = outMaterials;

                        if (outMesh.meshAsset?.meshResource?.generateColliders ?? false)
                        {
                            var meshCollider = meshEntity.AddComponent<MeshCollider3D>();

                            meshCollider.mesh = outMesh;

                            var body = meshEntity.AddComponent<RigidBody3D>();

                            body.motionType = BodyMotionType.Static;
                        }
                    }
                }
            }
        }

        return baseEntity;
    }
}
