using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace StudioVoice;

// The installed 0.25 hospital scene statically batches Bathroom_Mirror (3)
// into submesh 1 of Combined Mesh 30. Its 18 quads share one LZ4 block.
// Read that block in place. Never load the hospital's behaviours or cameras.
internal static class HospitalMirror {
    const string FileName="spjob_scenes_all_fa37453a8a3dc952cdbd7f122f6d0cc7.bundle";
    static int Length(BinaryReader r,int length){
        if(length==15){
            int n;
            do{n=r.ReadByte();length=checked(length+n);}while(n==255);
        }
        return length;
    }
    static byte[] ReadBlock(){
        var path=Path.Combine(Application.streamingAssetsPath,"aa","StandaloneWindows64",FileName);
        using var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite);
        if(file.Length!=694834507)throw new InvalidDataException("Hospital bundle version changed.");
        file.Position=665114309;
        using var source=new BinaryReader(file);
        using var r=new BinaryReader(new MemoryStream(source.ReadBytes(70745),false));
        var b=new byte[131072];int at=0;
        while(at<b.Length){
            int tag=r.ReadByte(),n=Length(r,tag>>4);
            if(n>b.Length-at||r.Read(b,at,n)!=n)throw new InvalidDataException();
            at+=n;if(at==b.Length)break;
            int distance=r.ReadUInt16(),count=checked(4+Length(r,tag&15));
            if(distance==0||distance>at||count>b.Length-at)throw new InvalidDataException();
            for(int i=0;i<count;i++,at++)b[at]=b[at-distance];
        }
        return b;
    }
    public static Mesh Create(float width,float height){
        var b=ReadBlock();
        var v=new Vector3[72];var normals=new Vector3[72];var uv=new Vector2[72];
        var groups=new[]{new List<int>(),new List<int>(),new List<int>()};
        // Convert the original +X face to +Z and expand only the central span,
        // keeping the outer trim and the setback at their original thickness.
        float stretch(float t,float span,float half)=>Mathf.Sign(t)*(span*.5f-(half-Mathf.Abs(t)));
        for(int i=0;i<v.Length;i++){
            int p=86016+i*56;
            float x=8.011f+BitConverter.ToSingle(b,p+8);
            float y=BitConverter.ToSingle(b,p+4)-1.74f;
            float z=BitConverter.ToSingle(b,p)+10.1461f;
            if(!(Mathf.Abs(Mathf.Abs(x)-.425f)<.03f&&Mathf.Abs(Mathf.Abs(y)-.575f)<.03f&&Mathf.Abs(z)<.08f))throw new InvalidDataException("Mirror bounds changed.");
            v[i]=new Vector3(stretch(x,width,.45f),stretch(y,height,.60f),z);
            normals[i]=new Vector3(BitConverter.ToSingle(b,p+20),BitConverter.ToSingle(b,p+16),BitConverter.ToSingle(b,p+12));
            uv[i]=new Vector2(x>0?1:0,y>0?1:0);
            if(i%4==0){
                int group=i==20?2:i>=56?1:0;
                foreach(int j in new[]{0,2,1,0,3,2})groups[group].Add(i+j);
            }
        }
        var mesh=new Mesh{name="Bathroom_Mirror (3) · Studio",vertices=v,normals=normals,uv=uv,subMeshCount=3};
        for(int i=0;i<groups.Length;i++)mesh.SetTriangles(groups[i],i);
        mesh.RecalculateBounds();return mesh;
    }
}