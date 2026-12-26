using System;
using System.Numerics;
using static System.MathF;

namespace PovPlus.Windows;

internal static partial class LensPreview
{
    private partial struct Shot
    {
        private void Wakes(Configuration cfg, PreviewSimulation route, float fov, float pitch, Vector3 anchor)
        {
            if (Frame.Speed <= 0 || Scene == "mounted") return;
            // Absolute positions of the wing tips in the preceding 0.45 s.
            var left = PaperDart.Tip(anchor,Frame.Rotation,-1);
            var right = PaperDart.Tip(anchor,Frame.Rotation,1);
            for (int i=1;i<=18 && Time>=i*.025f;++i)
            {
                var past = route.At(cfg,Scene,Time-i*.025f,fov,Frame.Aspect,pitch);
                var origin = anchor + (past.Travel-Frame.Travel);
                var a = PaperDart.Tip(origin,past.Rotation,-1);
                var b = PaperDart.Tip(origin,past.Rotation,1);
                var color = 0x00fff1acu | (uint)((118 + 65*Frame.Glide)*Frame.Speed*(1-i/18f))<<24;
                Camera.Line(D,a,left,color,1+Frame.Glide);
                Camera.Line(D,b,right,color,1+Frame.Glide);
                left=a; right=b;
            }
        }

        internal void Fly(Configuration cfg, PreviewSimulation route, float fov, float pitch)
        {
            var anchor = new Vector3(0,2.12f,0);
            var q = Frame.Rotation;
            Wakes(cfg,route,fov,pitch,anchor);
            var wing = Vector3.Transform(Vector3.UnitX,q);
            PaperDart.Draw(D,Camera,anchor,wing,Vector3.Transform(-Vector3.UnitZ,q),Vector3.Transform(Vector3.UnitY,q));
        }

        internal void Reticle()
        {
            if (Frame.Reticle <= 0) return;
            var dir = new Vector2(Cos(Frame.ReticleBank),Sin(Frame.ReticleBank));
            uint shadow = ((uint)(175*Frame.Reticle)<<24) | 0x1f120eu;
            uint ink = ((uint)(255*Frame.Reticle)<<24) | 0xffffffu;
            var line = dir * Max(Min(H,Size.X)*.052f,10);
            for (int s=-1;s<=1;s+=2)
            {
                D.AddLine(Center + s*line*.28f,Center + s*line,shadow,3);
                D.AddLine(Center + s*line*.28f,Center + s*line,ink,1.5f);
            }
            D.AddCircleFilled(Center,2.55f,shadow);
            D.AddCircleFilled(Center,1.6f,ink);
        }

        internal void Walker(Configuration config, FirstPersonPreview? fp)
        {
            var bend = fp?.Bend ?? 0;
            Mannequin(bend,fp?.Hide ?? false);
            if (fp is not { } pose) return;
            var head = new Vector3(0,.92f+.77f*Cos(bend),-.77f*Sin(bend));
            if (Scene=="appearance")
            {
                if (pose.Hide && config.FirstPersonFullHeadShadow)
                    D.AddCircle(Camera.Project(head),Camera.Scale(head)*.122f,SettingsTheme.Ghost,32,1.3f);
                if (pose.Hide && !config.FirstPersonFullHeadShadow && pose.Approach>config.FirstPersonDetailHideRadius)
                {
                    for (int sign=-1; sign<=1; sign+=2)
                    {
                        var ear = head + Vector3.UnitX*(.09f*sign);
                        if (config.FirstPersonPreserveEars)
                            Camera.Triangle(D,ear,ear+new Vector3(.025f*sign,.17f,0),head+Vector3.UnitY*.115f,SettingsTheme.Paper);
                        if (config.FirstPersonPreserveHair)
                            Camera.Line(D,ear,ear+new Vector3(0,-.16f,.12f),SettingsTheme.Paper,2.5f);
                    }
                }
                float alpha = config.FirstPersonReduceSelfVfx && pose.Approach<config.FirstPersonVfxRadius
                    ? Math.Clamp(config.FirstPersonVfxOpacity,0,1) : 1;
                for(int i=0;i<7;++i)
                {
                    float theta=Time*PI/2+Tau*i/7;
                    var dot=head+new Vector3(.18f*Sin(theta),.11f*Sin(theta*2),.18f*Cos(theta));
                    D.AddCircleFilled(Camera.Project(dot),2.1f,(uint)(alpha*225)<<24|0xffed8eu,8);
                }
            }
            var right = Vector3.Normalize(Vector3.Cross(pose.Forward,pose.Up));
            var dist = Math.Clamp(.68f / Max(.1f,Tan(pose.Fov*.5f)*Frame.Aspect),.22f,1.1f);
            var center = pose.Eye + pose.Forward*dist;
            var v=pose.Up*(dist*Tan(pose.Fov*.5f));
            var h=right*(v.Length()*Frame.Aspect);
            Span<Vector3> corners=stackalloc Vector3[] { center-h+v,center+h+v,center+h-v,center-h-v };
            for (int i=0;i<4;++i)
            {
                var a=corners[i]; var b=corners[(i+1)%4];
                Camera.Triangle(D,pose.Eye,a,b,0x137dd1ff);
                Camera.Line(D,pose.Eye,a,0x8e86d4ff);
                Camera.Line(D,a,b,0xb387dbff,1.4f);
                if (Scene=="eye")
                    Camera.Line(D,Vector3.Lerp(pose.Eye,a,pose.Near/dist),Vector3.Lerp(pose.Eye,b,pose.Near/dist),SettingsTheme.Lens,2);
            }
            Camera.Line(D,pose.Eye,center,SettingsTheme.Gold,1.7f);
            var eye=Camera.Project(pose.Eye);
            D.AddCircleFilled(eye,5,SettingsTheme.Navigation,16);
            D.AddCircleFilled(eye,3.3f,SettingsTheme.Gold,16);
        }
    }
}
