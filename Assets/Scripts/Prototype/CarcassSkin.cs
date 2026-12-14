using System.Collections.Generic;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// A render-only copy of the fallen skeleton. Per-bone physics translation
    /// and joint projection must never resize textured triangles. Keep the
    /// animated lengths and scales, and copy only joint rotation from physics.
    /// The original hierarchy owns collisions, networking and the haul anchor.
    /// </summary>
    internal sealed class CarcassSkin
    {
        private readonly struct Link
        {
            internal readonly Transform Source, Render;
            internal readonly Quaternion Rest;
            internal readonly float Limit;

            internal Link(Transform source,Transform render)
            {
                Source=source;
                Render=render;
                Rest=source.localRotation;
                string name=source.name;
                Limit=name.StartsWith("Spine") ? 8 : name.StartsWith("Tail") ? 15 :
                    name.StartsWith("Neck") || name=="Head_M" ? 14 : 18;
            }
        }

        private readonly List<Link> _links=new List<Link>(16);
        private readonly List<Link> _parents=new List<Link>(12);

        internal CarcassSkin(Transform root,Transform[] syncedParents, Rigidbody[] parts,float length)
        {
            var copies=new Dictionary<Transform,Transform>();
            Transform Copy(Transform source)
            {
                if(!source || source==root || !source.IsChildOf(root)) return source;
                if(copies.TryGetValue(source,out var existing)) return existing;
                var parent=Copy(source.parent);
                var bone=new GameObject("Skin "+source.name).transform;
                bone.SetParent(parent,false);
                bone.SetLocalPositionAndRotation(source.localPosition,source.localRotation);
                bone.localScale=source.localScale;
                copies.Add(source,bone);
                // Read intermediate bones from each reliable server baseline.
                if(source.TryGetComponent<Rigidbody>(out _)) _links.Add(new Link(source,bone));
                else if(syncedParents!=null && System.Array.IndexOf(syncedParents,source)>=0)
                    _parents.Add(new Link(source,bone));
                return bone;
            }
            foreach(var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if(!skin.enabled) continue;
                var bones=new Transform[parts.Length+1];
                bones[0]=root;
                for(int i=0;i<parts.Length;i++) bones[i+1]=Copy(parts[i].transform);
                BindFall(skin,bones,length);
                skin.rootBone=root;
            }
        }

        // Keep the exact textured pose at handoff. The live rigs use many
        // finger/toe helpers which can pull unrelated faces across the body
        // when the animation stops. Blend around actual physics pivots once.
        private readonly List<Mesh> _owned=new List<Mesh>(1);
        private void BindFall(SkinnedMeshRenderer skin,Transform[] bones,float length)
        {
            if(bones.Length<5) return;
            var mesh=new Mesh {name="Fallen "+skin.sharedMesh.name};
            _owned.Add(mesh);
            skin.BakeMesh(mesh,false);
            var vertices=mesh.vertices;
            var weights=new BoneWeight[vertices.Length];
            var poses=new Matrix4x4[bones.Length];
            var sites=new Vector3[bones.Length];
            var toWorld=skin.transform.localToWorldMatrix;
            for(int i=0;i<bones.Length;i++)
            {
                poses[i]=bones[i].worldToLocalMatrix*toWorld;
                sites[i]=bones[i].position;
            }
            sites[0]=bones[0].GetComponent<Rigidbody>().worldCenterOfMass;
            var distances=new float[5];
            var ids=new int[5];
            float softness=length*length*.0036f;
            for(int i=0;i<vertices.Length;i++)
            {
                Vector3 world=toWorld.MultiplyPoint3x4(vertices[i]);
                for(int k=0;k<5;k++) distances[k]=float.PositiveInfinity;
                for(int j=0;j<sites.Length;j++)
                {
                    float dist=(world-sites[j]).sqrMagnitude;
                    if(dist>=distances[4]) continue;
                    int k=4;
                    while(k>0 && dist<distances[k-1])
                    {
                        distances[k]=distances[k-1]; ids[k]=ids[k-1]; k--;
                    }
                    distances[k]=dist; ids[k]=j;
                }
                // Fade influence to zero at the fifth neighbour, so a change
                // of nearest set does not create a discontinuity across a face.
                float sum=0;
                for(int k=0;k<4;k++)
                {
                    float w=(distances[4]-distances[k])/(softness+distances[k]);
                    distances[k]=w;
                    sum+=w;
                }
                if(sum<=1e-7f) { distances[0]=1;sum=1; }
                weights[i]=new BoneWeight {boneIndex0=ids[0],boneIndex1=ids[1],
                    boneIndex2=ids[2],boneIndex3=ids[3],weight0=distances[0]/sum,
                    weight1=distances[1]/sum,weight2=distances[2]/sum,weight3=distances[3]/sum};
            }
            mesh.bindposes=poses;
            mesh.boneWeights=weights;
            skin.quality=SkinQuality.Bone4;
            skin.bones=bones;
            skin.sharedMesh=mesh;
            skin.localBounds=new Bounds(Vector3.zero,Vector3.one*(length*2.5f));
        }

        internal void Dispose()
        {
            foreach(var mesh in _owned) Object.Destroy(mesh);
        }

        internal void Follow()
        {
            foreach(var link in _parents)
                link.Render.SetLocalPositionAndRotation(link.Source.localPosition,link.Source.localRotation);
            foreach(var link in _links)
            {
                // Never write into a Rigidbody or snap a limb to the ground.
                var rotation=Quaternion.RotateTowards(link.Rest,link.Source.localRotation,link.Limit);
                if(Quaternion.Dot(rotation,link.Render.localRotation)<.9999999f)
                    link.Render.localRotation=rotation;
            }
        }
    }
}
