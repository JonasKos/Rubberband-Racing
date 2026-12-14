using UnityEngine;

namespace RubberbandRacing.Floor
{
    // All of the small details share the props mesh, its draw call and the room-to-lawn transition.
    public static partial class BedroomMeshes
    {
        static readonly Color Navy = S(.14f, .23f, .37f);
        static readonly Color Gold = S(1f, .73f, .2f, .56f);
        static readonly Color Teal = S(.14f, .57f, .6f);
        static readonly Color Red = S(.93f, .29f, .18f);
        static readonly Color Cream = S(1f, .94f, .77f, .2f);

        static void WallDecor(MeshKit k, BedroomPlan p)
        {
            var r = p.room;
            var paint = S(.48f, .71f, .75f, .2f);
            // One-sided ceiling. It disappears for the overhead vote camera.
            float h = p.wallHeight;
            k.Quad(new(r.xMin, h, r.yMin), new(r.xMin, h, r.yMax), new(r.xMax, h, r.yMax),
                new(r.xMax, h, r.yMin), RoomTextures.AtlasRect(0), White);

            void Trim(Vector3 centre, float yaw, float span)
            {
                k.Push(centre, Quaternion.Euler(0, yaw, 0));
                k.RoundedBox(new(0, .29f, -.005f), new(span, .49f, .01f), 0, paint, 1);
                int panels = Mathf.RoundToInt(span / .39f);
                for (int i = 1; i < panels; i++)
                    k.RoundedBox(new(span * (i / (float)panels - .5f), .3f, -.013f),
                        new(.028f, .44f, .007f), .003f, S(.60f,.79f,.8f), 2);
                k.RoundedBox(new(0, .534f, -.011f), new(span, .036f, .022f), .005f, White, 3);
                k.RoundedBox(new(0, .5f, -.012f), new(span, .011f, .012f), 0, Gold, 1);
                k.RoundedBox(new(0, h - .045f, -.024f), new(span, .09f, .048f), .012f, White, 3);
                k.Pop();
            }
            Trim(new(0,0,r.yMax), 0, r.width);
            Trim(new(0,0,r.yMin), 180, r.width);
            Trim(new(r.xMax,0,r.center.y), 90, r.height);
            Trim(new(r.xMin,0,r.center.y), -90, r.height);

            // A pair of shallow scallops strung above the child's pictures.
            Color[] team = { Red, Gold, Teal, White, Navy };
            void Garland(Vector3 start, float yaw, float span)
            {
                k.Push(start, Quaternion.Euler(0, yaw, 0));
                const int count = 18;
                Vector3 Hook(int i)
                {
                    float t = i / (float)count;
                    return new Vector3(span * t, -.37f * Mathf.Abs(Mathf.Sin(t * 2 * Mathf.PI)), -.05f);
                }
                for (int i = 0; i < count; i++)
                {
                    var a = Hook(i);
                    var b = Hook(i + 1);
                    k.Cylinder(a,b,.006f,5,Wood,false);
                    var tip = (a + b) * .5f + new Vector3(0,-.242f,-.016f);
                    k.Quad(tip - Vector3.right * .008f, tip + Vector3.right * .008f,
                        Vector3.Lerp(a,b,.91f), Vector3.Lerp(a,b,.09f), RoomTextures.AtlasRect(0), team[i % team.Length]);
                }
                k.Pop();
            }
            Garland(new(r.xMin + .16f,h - .18f,r.yMax), 0, r.width - .32f);
            Garland(new(r.xMax,h - .18f,r.yMax - .16f), 90, r.height - .32f);
        }

        // Follow an arc around each mattress edge, then hang vertically. The hem ripples
        // a little more than the top. Adjacent patches share vertices across the creases.
        static void Quilt(MeshKit k)
        {
            Vector3 Point(float u, float v)
            {
                float s = u * 2 - 1, d = Mathf.Abs(s) * .89f;
                float bend = Mathf.Max(0, d - .45f);
                float angle = Mathf.Min(bend / .082f, Mathf.PI * .5f);
                float wave = Mathf.Sin(v * 35) * .012f + Mathf.Cos(v * 15) * .009f;
                float drop = Mathf.Max(0, bend - .082f * Mathf.PI * .5f);
                float bulge = .009f * Mathf.Abs(Mathf.Sin(u * 9 * Mathf.PI) * Mathf.Sin(v * 7 * Mathf.PI));
                float x = Mathf.Min(d, .45f) + Mathf.Sin(angle) * (.082f + bulge) + drop * (wave * 2 + .027f);
                float y = .496f + Mathf.Cos(angle) * (.082f + bulge) - drop + wave * (.22f + drop * 2);
                return new Vector3(Mathf.Sign(s) * x, y, -.961f + 1.48f * v);
            }

            k.Fabric(45,35,Point,RoomTextures.AtlasRect(RoomTextures.QuiltPrint, .0006f),Color.white.WithA(.12f));
        }

        static void BedTrim(MeshKit k)
        {
            // Enamel number plate and beech top rails.
            k.RoundedBox(new(0,.66f,-1),new(1.06f,.058f,.082f),.018f,Wood,4);
            k.RoundedBox(new(0,1.085f,1),new(1.06f,.058f,.082f),.018f,Wood,4);
            foreach (float x in new[] { -.43f, .43f })
                k.RoundedBox(new(x,.36f,-1.032f),new(.05f,.56f,.024f),.008f,Teal,3);
            k.Panel(new(0,.365f,-1.032f),Vector3.back,Vector3.right,new(.84f,.12f),
                RoomTextures.AtlasRect(RoomTextures.Checks), White);
            k.RoundedBox(new(0,.365f,-1.045f),new(.308f,.308f,.036f),.015f,Red,3);
            k.Panel(new(0,.365f,-1.064f),Vector3.back,Vector3.right,new(.28f,.28f),
                RoomTextures.AtlasRect(RoomTextures.Roundel),White);
            for (int i = -2; i <= 2; i++)
                k.RoundedBox(new(.174f * i,.822f,.953f),new(.166f,.42f,.08f),.04f,Teal,5);
        }

        static void StarPillow(MeshKit k, Vector3 at, float tilt, float size)
        {
            k.Push(at, Quaternion.Euler(12, 0, tilt), Vector3.one * size);
            var plush = S(1,.76f,.16f,.12f);
            // One continuous stuffed shape, with a slightly rounded point at each tip.
            Vector3 Star(float u, float v)
            {
                float a = u * 2 * Mathf.PI, t = v * Mathf.PI;
                float s = v == 0 || v == 1 ? 0 : Mathf.Sin(t);
                float r = s * (.14f + .036f * s * s * Mathf.Cos(5 * a));
                return new Vector3(r * Mathf.Sin(a), r * Mathf.Cos(a), -.08f * Mathf.Cos(t));
            }
            k.Fabric(40,16,Star,new Rect(MeshKit.WhiteUv, Vector2.zero),plush);
            foreach(float x in new[] { -.043f, .043f })
            {
                k.Sphere(new(x,.012f,-.077f),new(.016f,.026f,.013f),Navy,4);
                k.Sphere(new(x * 1.47f,-.012f,-.071f),new(.032f,.016f,.009f),Red,4);
                k.Cylinder(new(x * .4f,-.014f,-.08f),new(0,-.023f,-.08f),.004f,6,Navy);
            }
            k.Pop();
        }

        static void Beanbag(MeshKit k)
        {
            // A low reading chair with a flared back and cream piping.
            var fabric = S(.92f, .32f, .17f, .13f);
            var shadow = S(.62f, .17f, .12f, .1f);
            var light = S(1, .45f, .23f, .13f);
            for (int i = 0; i < 4; i++)
            {
                Vector3 foot = new(i % 2 == 0 ? -.272f : .272f,0,i < 2 ? -.235f : .235f);
                k.Cylinder(foot,foot + Vector3.up * .1f,.031f,12,Wood,true,.048f);
            }
            k.RoundedBox(new(0,.145f,0),new(.724f,.17f,.65f),.073f, shadow,4);
            k.RoundedBox(new(0,.159f,0),new(.732f,.167f,.663f),.073f, fabric,5);
            k.RoundedBox(new(0,.25f,-.094f),new(.524f,.147f,.534f),.07f, light,6);
            k.RoundedBox(new(0,.245f,-.094f),new(.512f,.009f,.54f),.004f, Cream,2);
            k.Push(new(0,.419f,.215f), Quaternion.Euler(10,0,0));
            k.RoundedBox(Vector3.zero,new(.746f,.575f,.20f),.10f,fabric,6);
            k.RoundedBox(new(0,.053f,-.09f),new(.56f,.411f,.123f),.058f,light,6);
            for (int i = -1; i <= 1; i++)
                k.Sphere(new(i * .156f,.138f,-.15f),new(.033f,.033f,.017f),shadow,4);
            k.Pop();
            foreach (float x in new[] { -.303f,.303f })
            {
                k.RoundedBox(new(x,.29f,-.048f),new(.15f,.316f,.557f),.075f,fabric,6);
                k.RoundedBox(new(x,.413f,-.055f),new(.174f,.138f,.585f),.069f,light,6);
                k.Cylinder(new(x,.413f,-.352f),new(x,.413f,-.345f),.043f,20,Cream);
                k.Cylinder(new(x,.413f,-.356f),new(x,.413f,-.35f),.033f,20,fabric);
            }
            StarPillow(k,new(.05f,.439f,-.058f),13,.94f);
        }

        static void BookDetails(MeshKit k, float x, float y, float w, float h)
        {
            // Foil bands and a little paper spine label.
            void Label(float level, float width, float height, Color c) =>
                k.Panel(new(x,y + h * level,-.121f),Vector3.back,Vector3.right,
                    new(w * width,height),RoomTextures.AtlasRect(0),c);
            Label(.87f,.94f,.006f,Gold);
            Label(.16f,.94f,.005f,Gold);
            Label(.65f,.66f,.044f,Cream);
            Label(.667f,.46f,.006f,Navy);
            Label(.613f,.36f,.004f,Red);
        }

        static void PrizeShelf(MeshKit k, float shelf, float top)
        {
            // Turned cups, handles and a little brass plaque on each plinth.
            void Cup(float x, float y, float size, Color metal)
            {
                k.Push(new Vector3(x,y,-.04f),Quaternion.identity,Vector3.one * size);
                k.RoundedBox(new(0,.029f,0),new(.153f,.058f,.12f),.008f,Navy,3);
                k.RoundedBox(new(0,.03f,-.062f),new(.095f,.022f,.005f),.002f,Gold,2);
                void Turn(float y0, float y1, float r0, float r1) =>
                    k.Cylinder(Vector3.up * y0,Vector3.up * y1,r0,18,metal,true,r1);
                Turn(.058f,.08f,.06f,.026f);
                Turn(.08f,.137f,.018f,.018f);
                Turn(.132f,.168f,.023f,.063f);
                Turn(.168f,.243f,.063f,.081f);
                Turn(.243f,.254f,.086f,.086f);
                k.Cylinder(Vector3.up * .254f, Vector3.up * .255f,.073f,20,Wood);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector3 a = new(side * .075f,.224f,0), b = new(side * .112f,.224f,0);
                    var c = b + Vector3.down * .035f;
                    k.Cylinder(a,b,.009f,8,metal);
                    k.Cylinder(b,c,.009f,8,metal);
                    k.Cylinder(c,new(side * .05f,.148f,0),.009f,8,metal);
                }
                k.Pop();
            }
            Cup(-.32f, shelf, .89f, S(.75f, .85f, .88f, .72f));
            Cup(0, shelf, 1.17f, Gold);
            Cup(.32f, shelf, .75f, S(.82f, .45f, .25f, .64f));
            // A display model at twice the scale of the train on the floor.
            k.Push(new(.29f,top,0),Quaternion.Euler(0,-104,0),Vector3.one * 2.85f);
            TrainCar(k,0);
            k.Pop();
        }

        static void ChestTrim(MeshKit k)
        {
            k.RoundedBox(new(0,.406f,0),new(.717f,.04f,.453f),.008f,Wood,3);
            k.RoundedBox(new(0,.034f,0),new(.718f,.055f,.452f),.012f,Teal,3);
            k.Panel(new(0,.212f,-.222f),Vector3.back,Vector3.right,new(.66f,.093f),
                RoomTextures.AtlasRect(RoomTextures.Checks),White);
            foreach (float x in new[] { -.25f, .25f })
            {
                k.RoundedBox(new(x,.23f,-.224f),new(.041f,.35f,.013f),.005f,Teal,3);
                k.RoundedBox(new(x,.381f,-.232f),new(.054f,.072f,.014f),.005f,Gold,3);
                k.Sphere(new(x,.377f,-.24f),Vector3.one * .021f,Navy,3);
            }
            k.RoundedBox(new(0,.213f,-.233f),new(.19f,.19f,.028f),.013f,Red,3);
            k.Panel(new(0,.213f,-.248f),Vector3.back,Vector3.right,new(.166f,.166f),
                RoomTextures.AtlasRect(RoomTextures.Roundel),White);
            k.Push(new(-.057f,.438f,.119f),Quaternion.Euler(0,185,0),Vector3.one * .72f);
            Bear(k);
            k.Pop();
        }

        static void MountainStation(MeshKit k)
        {
            // A lift-off wooden village inside the track, clear of the moving stock.
            k.Push(new(.034f,0,.053f),Quaternion.Euler(0,-12,0));
            k.RoundedBox(new(0,.009f,0),new(.292f,.018f,.169f),.007f,Wood,3);
            k.RoundedBox(new(0,.072f,0),new(.226f,.11f,.105f),.006f,Cream,3);
            k.RoundedBox(new(0,.067f,-.054f),new(.042f,.092f,.007f),.003f,Teal,2);
            for (int side = -1; side <= 1; side += 2)
            {
                k.RoundedBox(new(.07f * side,.079f,-.054f),new(.049f,.044f,.007f),.003f,Navy,2);
                k.RoundedBox(new(.07f * side,.079f,-.058f),new(.005f,.045f,.003f),0,Cream,1);
                k.Push(new(0,.147f,.04f * side),Quaternion.Euler(31f * side,0,0));
                k.RoundedBox(Vector3.zero,new(.266f,.022f,.103f),.006f,Red,3);
                k.Pop();
            }
            k.RoundedBox(new(-.071f,.17f,.038f),new(.03f,.073f,.03f),.003f,Navy,2);
            k.Cylinder(new(0,.139f,-.09f),new(0,.139f,-.096f),.023f,20,Gold);
            k.Cylinder(new(0,.139f,-.096f),new(0,.139f,-.098f),.019f,20,White);
            k.Cylinder(new(0,.139f,-.1f),new(.012f,.139f,-.1f),.002f,6,Navy);
            k.Cylinder(new(0,.139f,-.1f),new(0,.154f,-.1f),.002f,6,Navy);
            k.Pop();
            void Fir(float x, float z, float scale)
            {
                k.Push(new Vector3(x,0,z), Quaternion.identity, Vector3.one * scale);
                k.Cylinder(Vector3.zero,Vector3.up * .075f,.016f,10,Wood);
                k.Cylinder(Vector3.up * .046f,Vector3.up * .158f,.068f,12,Teal,true,.012f);
                k.Cylinder(Vector3.up * .096f,Vector3.up * .211f,.056f,12,S(.3f,.66f,.47f),true,.005f);
                k.Pop();
            }
            Fir(-.197f,.063f,1.18f);
            Fir(-.235f,-.066f,.74f);
            Fir(.254f,.073f,.86f);
        }
    }
}
