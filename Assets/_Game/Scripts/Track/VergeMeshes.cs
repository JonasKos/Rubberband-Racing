using UnityEngine;

namespace RubberbandRacing.Track
{
    /// <summary>Two reusable patches. X/Z span one tile, Y is in metres. UV.x is
    /// height along a blade, UV.y distinguishes grass, flower groups and stones.</summary>
    public static class VergeMeshes
    {
        static Vector3 Direction(float angle) => new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        static Vector3 Across(Vector3 d) => new Vector3(-d.z, 0, d.x);

        // A footprint in the same tangent plane as the roots, drawn only at close range.
        static void Footprint(StadiumBuilder.Buf b, Vector3 p, float radius)
        {
            Vector3 x = Vector3.right*radius, z = Vector3.forward*radius;
            p.y += .005f;
            b.Quad(p-x-z,p+x-z,p-x+z,p+x+z,Vector3.up,Color.white,new Rect(-1,-1,2,2));
        }

        public static Mesh Turf(StadiumBuilder.Buf contacts)
        {
            var rng = new System.Random(137);
            float R() => (float)rng.NextDouble();
            var b = new StadiumBuilder.Buf();
            var up = Vector3.up;
            var dark = new Color(.09f,.185f,.105f);
            var lime = new Color(.8f,.85f,.34f);
            var leaf = new Color(.31f,.64f,.32f);
            for (int k = 0; k < 225; k++)
            {
                var root = new Vector3((k%15+R())/15-.5f,0,(k/15+R())/15-.5f);
                float size = .07f + R()*.084f;
                Footprint(contacts,root,.084f);
                float heading = R()*6.28f;
                float tint = R();
                for (int j = 0; j < 5; j++)
                {
                    Vector3 d = Direction(heading+j*2.4f+R()*.67f);
                    Vector3 p = root + d*(R()*.034f);
                    float h = size*(.64f+R()*.62f);
                    Vector3 w = Across(d)*(.0038f+R()*.0043f);
                    Vector3 bend = d*(.012f + .036f*R());
                    Vector3 mid = p + up*h*.54f + bend*.23f, tip = p + up*h + bend;
                    Color c = Color.Lerp(leaf,lime,.57f*tint+.43f*R());
                    Vector3 normal = (up - d*.58f).normalized;
                    int a = b.Add(p-w-up*.041f,normal,dark,Vector2.zero);
                    b.Add(p+w-up*.041f,normal,dark,Vector2.zero);
                    b.Add(mid-w*.72f,normal,Color.Lerp(dark,c,.54f),new Vector2(.54f,0));
                    b.Add(mid+w*.72f,normal,Color.Lerp(dark,c,.76f),new Vector2(.54f,0));
                    b.Add(tip,normal,c,Vector2.right);
                    b.Tri(a,a+1,a+2,normal);
                    b.Tri(a+2,a+1,a+3,normal);
                    b.Tri(a+2,a+3,a+4,normal);
                }
                // A lighter, finer layer fills the gaps between the larger curled leaves.
                for (int j=0; j<5; j++)
                {
                    Vector3 d = Direction(R()*Mathf.PI*2);
                    Vector3 p = root+d*R()*.047f;
                    Vector3 w = Across(d)*.006f;
                    Vector3 tip = p + d*(.013f+R()*.019f) + up*size*(.48f+R()*.69f);
                    int a = b.Add(p-w-up*.023f,up,dark,Vector2.zero);
                    b.Add(p+w-up*.023f,up,dark,Vector2.zero);
                    b.Add(tip,up,Color.Lerp(leaf,lime,R()*.84f),Vector2.right);
                    b.Tri(a,a+1,a+2,up);
                }
            }

            // Scattered daisies and buttercups. The shader grows only a subset
            // of the groups on each patch and bends heads and stems together.
            for (int k=1; k<=5; k++)
            {
                var centre = new Vector3(R()*.7f-.35f,0,R()*.7f-.35f);
                Color petals = k%2 == 0 ? new Color(1,.77f,.12f) : new Color(1,.98f,.85f);
                for (int j=0; j<5; j++)
                {
                    var p = centre + Direction(R()*6.28f)*(.15f*R());
                    var head = p + up*(.15f+.085f*R()) + Direction(R()*6.28f)*.024f;
                    var w = Direction(R()*6.28f)*.0028f;
                    var uv = new Vector2(1,k);
                    int stem = b.Add(p-w-up*.04f,up,dark,new Vector2(0,k));
                    b.Add(p+w-up*.04f,up,dark,new Vector2(0,k));
                    b.Add(head,up,leaf,uv);
                    b.Tri(stem,stem+1,stem+2,up);
                    float radius = .013f+.009f*R();
                    Vector3 tilt = Direction(6.28f*R())*.9f;
                    int hub = b.Add(head,up,new Color(1,.52f,.04f),uv);
                    for (int l=0; l<6; l++)
                    {
                        Vector3 v = Direction(l*Mathf.PI/3)*radius;
                        Vector3 edge = v + up*Vector3.Dot(v,tilt);
                        int a = b.Add(head+edge*.34f,up,new Color(1,.72f,.09f),uv);
                        b.Add(head+edge+Across(v)*.44f+up*.006f,up,petals,uv);
                        b.Add(head+edge-Across(v)*.44f+up*.006f,up,petals,uv);
                        b.Tri(a,a+1,a+2,up);
                        if (l>0) b.Tri(hub,a,a-3,up);
                    }
                    b.Tri(hub,hub+1,hub+1+5*3,up);
                }
            }
            return b.ToMesh("Cropped turf");
        }

        public static Mesh Stones(StadiumBuilder.Buf contacts)
        {
            var rng = new System.Random(768);
            float R() => (float)rng.NextDouble();
            var b = new StadiumBuilder.Buf();
            var uv = new Vector2(0,-1);
            var light = new Color(.91f,.815f,.64f);
            var shade = new Color(.64f,.53f,.39f);
            var slate = new Color(.58f,.55f,.51f);
            var rim = new Vector3[5];
            var top = new Vector3[5];
            for (int k=0; k<117; k++)
            {
                var p = new Vector3(R()-.5f,0,R()-.5f);
                float size = .008f + .028f*Mathf.Pow(R(),2);
                float h = size*(.47f+R()*.55f);
                Footprint(contacts,p,size*2.1f);
                Color c = R()<.17f ? slate : Color.Lerp(shade,light,R());
                float angle = R()*6.28f;
                Vector3 axis = Direction(angle);
                for (int j=0; j<5; j++)
                {
                    float t = j*Mathf.PI*.4f+R()*.32f;
                    Vector3 v = axis*Mathf.Cos(t) + Across(axis)*(.74f*Mathf.Sin(t));
                    rim[j] = p + (v*(.86f+R()*.43f)-Vector3.up*.35f)*size;
                    top[j] = p + (v*.51f + axis*.13f)*size + Vector3.up*h*(.58f+.31f*R());
                }
                var tip = p + Vector3.up*h + axis*size*.13f;
                for (int j=0; j<5; j++)
                {
                    int l = (j+1)%5;
                    Vector3 n = Vector3.Cross(top[j]-rim[j],rim[l]-rim[j]).normalized;
                    int a = b.Add(rim[j],n,c*.47f,uv);
                    b.Add(rim[l],n,c*.47f,uv);
                    b.Add(top[j],n,c,uv);
                    b.Add(top[l],n,c,uv);
                    b.Tri(a,a+1,a+2,n);
                    b.Tri(a+2,a+1,a+3,n);
                    n = Vector3.Cross(tip-top[j],top[l]-top[j]).normalized;
                    a = b.Add(top[j],n,c,uv);
                    b.Add(top[l],n,c,uv);
                    b.Add(tip,n,c*1.12f,uv);
                    b.Tri(a,a+1,a+2,n);
                }
            }
            return b.ToMesh("Loose aggregate");
        }
    }
}
