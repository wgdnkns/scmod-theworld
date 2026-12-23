using Engine;
using Engine.Graphics;
using Game;

namespace TheWorldMod
{
    /// <summary>
    /// 「世界」替身模型渲染器：按 JCraft 的基岩版骨骼与动画数据，用世界空间贴图批次逐面绘制方块模型。
    /// 由 TheWorldModLoader 驱动位置、朝向、动画与透明度，挂载在 SubsystemParticles 上随相机绘制。
    /// </summary>
    public class TheWorldStandRenderer : ParticleSystemBase
    {
        // 每个面的 4 个顶点：角点选择 (x高, y高, z高) 与 uv 选择 0=(u1,v1) 1=(u2,v1) 2=(u1,v2) 3=(u2,v2)
        // 面顺序与 TheWorldModelData 一致：north, east, south, west, up, down
        static readonly int[][] FaceCorners = new int[][]
        {
            new int[] { 1, 1, 0, 0, 0, 1, 0, 1, 1, 0, 0, 2, 0, 0, 0, 3 },
            new int[] { 1, 1, 1, 0, 1, 1, 0, 1, 1, 0, 1, 2, 1, 0, 0, 3 },
            new int[] { 0, 1, 1, 0, 1, 1, 1, 1, 0, 0, 1, 2, 1, 0, 1, 3 },
            new int[] { 0, 1, 0, 0, 0, 1, 1, 1, 0, 0, 0, 2, 0, 0, 1, 3 },
            new int[] { 0, 1, 0, 0, 1, 1, 0, 1, 0, 1, 1, 2, 1, 1, 1, 3 },
            new int[] { 0, 0, 1, 0, 1, 0, 1, 1, 0, 0, 0, 2, 1, 0, 0, 3 }
        };

        static readonly Vector3 LightDirection = Vector3.Normalize(new Vector3(0.35f, 0.82f, -0.45f));

        public bool Visible;
        public Vector3 Position;
        public Vector3 Forward = Vector3.UnitZ;
        public int Animation = -1;
        public float AnimationTime;
        public float Alpha = 1f;
        public float Scale = TheWorldModelData.ModelScale;
        public bool RemoveRequested;

        readonly Mat34[] m_world = new Mat34[TheWorldModelData.Bones.Length];
        readonly Vector3[] m_rot = new Vector3[TheWorldModelData.Bones.Length];
        readonly Vector3[] m_pos = new Vector3[TheWorldModelData.Bones.Length];
        readonly Vector3[] m_scl = new Vector3[TheWorldModelData.Bones.Length];
        Texture2D m_texture;
        Vector3 m_right = -Vector3.UnitX;

        public override bool Simulate(float dt)
        {
            return RemoveRequested;
        }

        public override void Draw(Camera camera)
        {
            if (!Visible || Alpha <= 0.002f)
            {
                return;
            }
            if (m_texture == null)
            {
                m_texture = ContentManager.Get<Texture2D>("Textures/TheWorld", null, false);
                if (m_texture == null)
                {
                    return;
                }
            }

            TheWorldModel.Evaluate(Animation, AnimationTime, m_world, m_rot, m_pos, m_scl);

            // 将模型正面 -Z 对准视线，以胸口为轴俯仰，避免攻击起点随倾斜漂移。
            Vector3 f = Forward;
            Vector3 right = Vector3.Cross(f, Vector3.UnitY);
            if (right.LengthSquared() > 1e-6f)
                m_right = Vector3.Normalize(right);
            Vector3 up = Vector3.Normalize(Vector3.Cross(m_right, f));
            Vector3 x = Vector3.Cross(f, up);
            Mat34 orient = new Mat34
            {
                R0 = new Vector3(x.X, up.X, -f.X),
                R1 = new Vector3(x.Y, up.Y, -f.Y),
                R2 = new Vector3(x.Z, up.Z, -f.Z),
                T = (Vector3.UnitY - up) * TheWorldModLoader.StandChestHeight
            };
            Mat34 modelToWorld = Mat34.Mul(Mat34.Translation(Position), orient);
            modelToWorld = Mat34.Mul(modelToWorld, Mat34.Scale(new Vector3(Scale, Scale, Scale)));

            float invTex = 1f / TheWorldModelData.TextureSize;
            float alpha = MathUtils.Clamp(Alpha, 0f, 1f);
            byte alphaByte = (byte)(255f * alpha);

            // 顶点使用世界坐标，交由 SubsystemParticles 用 ViewProjectionMatrix 统一绘制。
            TexturedBatch3D batch = SubsystemParticles.PrimitivesRenderer.TexturedBatch(
                m_texture,
                true,
                0,
                DepthStencilState.Default,
                RasterizerState.CullNone,
                BlendState.AlphaBlend,
                SamplerState.PointClamp);

            ModelCube[] cubes = TheWorldModelData.Cubes;
            for (int ci = 0; ci < cubes.Length; ci++)
            {
                ModelCube cube = cubes[ci];
                Mat34 m = Mat34.Mul(modelToWorld, m_world[cube.Bone]);
                if (cube.Rotation.X != 0f || cube.Rotation.Y != 0f || cube.Rotation.Z != 0f)
                {
                    Mat34 c = Mat34.Mul(Mat34.Translation(cube.Origin), Mat34.RotEuler(cube.Rotation));
                    c = Mat34.Mul(c, Mat34.Translation(-cube.Origin));
                    m = Mat34.Mul(m, c);
                }

                float inf = cube.Inflate;
                Vector3 lo = new Vector3(cube.From.X - inf, cube.From.Y - inf, cube.From.Z - inf);
                Vector3 hi = new Vector3(cube.To.X + inf, cube.To.Y + inf, cube.To.Z + inf);

                for (int face = 0; face < 6; face++)
                {
                    Vector4 uv = cube.Faces[face];
                    float u1 = uv.X * invTex;
                    float v1 = uv.Y * invTex;
                    float u2 = uv.Z * invTex;
                    float v2 = uv.W * invTex;

                    int[] fc = FaceCorners[face];
                    Vector3 p0 = m.TransformPoint(Corner(lo, hi, fc[0], fc[1], fc[2]));
                    Vector3 p1 = m.TransformPoint(Corner(lo, hi, fc[4], fc[5], fc[6]));
                    Vector3 p2 = m.TransformPoint(Corner(lo, hi, fc[8], fc[9], fc[10]));
                    Vector3 p3 = m.TransformPoint(Corner(lo, hi, fc[12], fc[13], fc[14]));

                    Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                    float len = n.Length();
                    float lam = len > 1e-6f ? System.Math.Abs(Vector3.Dot(Vector3.Normalize(n), LightDirection)) : 0.5f;
                    float shade = 0.60f + 0.40f * lam;
                    byte sb = (byte)(255f * shade);

                    Color color = new Color(sb, sb, sb, alphaByte);
                    // FaceCorners 按上下两行存储；QueueQuad 按周界拆三角形，位置和 UV 必须同步绕行。
                    batch.QueueQuad(
                        p0, p1, p3, p2,
                        Uv(u1, v1, u2, v2, fc[3]),
                        Uv(u1, v1, u2, v2, fc[7]),
                        Uv(u1, v1, u2, v2, fc[15]),
                        Uv(u1, v1, u2, v2, fc[11]),
                        color);
                }
            }
        }

        static Vector3 Corner(Vector3 lo, Vector3 hi, int xHigh, int yHigh, int zHigh)
        {
            return new Vector3(xHigh != 0 ? hi.X : lo.X, yHigh != 0 ? hi.Y : lo.Y, zHigh != 0 ? hi.Z : lo.Z);
        }

        static Vector2 Uv(float u1, float v1, float u2, float v2, int index)
        {
            switch (index)
            {
                case 0: return new Vector2(u1, v1);
                case 1: return new Vector2(u2, v1);
                case 2: return new Vector2(u1, v2);
                default: return new Vector2(u2, v2);
            }
        }
    }
}
