using System;
using Engine;

namespace TheWorldMod
{
    public struct ModelBone
    {
        public string Name;
        public int Parent;
        public Vector3 Pivot;
        public Vector3 RestRotation;

        public ModelBone(string name, int parent, Vector3 pivot, Vector3 restRotation)
        {
            Name = name;
            Parent = parent;
            Pivot = pivot;
            RestRotation = restRotation;
        }
    }

    public struct ModelCube
    {
        public int Bone;
        public Vector3 From;
        public Vector3 To;
        public Vector3 Origin;
        public Vector3 Rotation;
        public float Inflate;
        public Vector4[] Faces;

        public ModelCube(int bone, Vector3 from, Vector3 to, Vector3 origin, Vector3 rotation, float inflate, Vector4[] faces)
        {
            Bone = bone;
            From = from;
            To = to;
            Origin = origin;
            Rotation = rotation;
            Inflate = inflate;
            Faces = faces;
        }
    }

    public struct ModelKey
    {
        public float Time;
        public Vector3 Value;
        public int Easing;

        public ModelKey(float time, Vector3 value, int easing)
        {
            Time = time;
            Value = value;
            Easing = easing;
        }
    }

    public class ModelChannel
    {
        public ModelKey[] Keys;

        public ModelChannel(ModelKey[] keys)
        {
            Keys = keys;
        }
    }

    public class ModelBoneAnim
    {
        public int Bone;
        public ModelChannel Rotation;
        public ModelChannel Position;
        public ModelChannel Scale;

        public ModelBoneAnim(int bone, ModelChannel rotation, ModelChannel position, ModelChannel scale)
        {
            Bone = bone;
            Rotation = rotation;
            Position = position;
            Scale = scale;
        }
    }

    public class ModelAnimation
    {
        public string Name;
        public float Length;
        public bool Loop;
        public bool Hold;
        public ModelBoneAnim[] Bones;

        public ModelAnimation(string name, float length, bool loop, bool hold, ModelBoneAnim[] bones)
        {
            Name = name;
            Length = length;
            Loop = loop;
            Hold = hold;
            Bones = bones;
        }
    }

    /// <summary>3x4 列向量约定矩阵：p' = R * p + T（与标准数学/Blockbench 列向量一致）。</summary>
    public struct Mat34
    {
        public Vector3 R0;
        public Vector3 R1;
        public Vector3 R2;
        public Vector3 T;

        public static readonly Mat34 Identity = new Mat34
        {
            R0 = new Vector3(1f, 0f, 0f),
            R1 = new Vector3(0f, 1f, 0f),
            R2 = new Vector3(0f, 0f, 1f),
            T = Vector3.Zero
        };

        public static Mat34 Translation(Vector3 t)
        {
            Mat34 m = Identity;
            m.T = t;
            return m;
        }

        public static Mat34 Scale(Vector3 s)
        {
            return new Mat34
            {
                R0 = new Vector3(s.X, 0f, 0f),
                R1 = new Vector3(0f, s.Y, 0f),
                R2 = new Vector3(0f, 0f, s.Z),
                T = Vector3.Zero
            };
        }

        public static Mat34 RotX(float deg)
        {
            float r = deg * (float)Math.PI / 180f;
            float c = (float)Math.Cos(r);
            float s = (float)Math.Sin(r);
            return new Mat34
            {
                R0 = new Vector3(1f, 0f, 0f),
                R1 = new Vector3(0f, c, -s),
                R2 = new Vector3(0f, s, c),
                T = Vector3.Zero
            };
        }

        public static Mat34 RotY(float deg)
        {
            float r = deg * (float)Math.PI / 180f;
            float c = (float)Math.Cos(r);
            float s = (float)Math.Sin(r);
            return new Mat34
            {
                R0 = new Vector3(c, 0f, s),
                R1 = new Vector3(0f, 1f, 0f),
                R2 = new Vector3(-s, 0f, c),
                T = Vector3.Zero
            };
        }

        public static Mat34 RotZ(float deg)
        {
            float r = deg * (float)Math.PI / 180f;
            float c = (float)Math.Cos(r);
            float s = (float)Math.Sin(r);
            return new Mat34
            {
                R0 = new Vector3(c, -s, 0f),
                R1 = new Vector3(s, c, 0f),
                R2 = new Vector3(0f, 0f, 1f),
                T = Vector3.Zero
            };
        }

        /// <summary>基岩版旋转顺序 ZYX：R = Rz * Ry * Rx。</summary>
        public static Mat34 RotEuler(Vector3 deg)
        {
            return Mul(Mul(RotZ(deg.Z), RotY(deg.Y)), RotX(deg.X));
        }

        public static Mat34 Mul(Mat34 a, Mat34 b)
        {
            Mat34 c;
            c.R0 = new Vector3(
                a.R0.X * b.R0.X + a.R0.Y * b.R1.X + a.R0.Z * b.R2.X,
                a.R0.X * b.R0.Y + a.R0.Y * b.R1.Y + a.R0.Z * b.R2.Y,
                a.R0.X * b.R0.Z + a.R0.Y * b.R1.Z + a.R0.Z * b.R2.Z);
            c.R1 = new Vector3(
                a.R1.X * b.R0.X + a.R1.Y * b.R1.X + a.R1.Z * b.R2.X,
                a.R1.X * b.R0.Y + a.R1.Y * b.R1.Y + a.R1.Z * b.R2.Y,
                a.R1.X * b.R0.Z + a.R1.Y * b.R1.Z + a.R1.Z * b.R2.Z);
            c.R2 = new Vector3(
                a.R2.X * b.R0.X + a.R2.Y * b.R1.X + a.R2.Z * b.R2.X,
                a.R2.X * b.R0.Y + a.R2.Y * b.R1.Y + a.R2.Z * b.R2.Y,
                a.R2.X * b.R0.Z + a.R2.Y * b.R1.Z + a.R2.Z * b.R2.Z);
            c.T = new Vector3(
                a.R0.X * b.T.X + a.R0.Y * b.T.Y + a.R0.Z * b.T.Z + a.T.X,
                a.R1.X * b.T.X + a.R1.Y * b.T.Y + a.R1.Z * b.T.Z + a.T.Y,
                a.R2.X * b.T.X + a.R2.Y * b.T.Y + a.R2.Z * b.T.Z + a.T.Z);
            return c;
        }

        public Vector3 TransformPoint(Vector3 p)
        {
            return new Vector3(
                R0.X * p.X + R0.Y * p.Y + R0.Z * p.Z + T.X,
                R1.X * p.X + R1.Y * p.Y + R1.Z * p.Z + T.Y,
                R2.X * p.X + R2.Y * p.Y + R2.Z * p.Z + T.Z);
        }
    }

    /// <summary>替身模型动画求值：按基岩版骨骼层级与关键帧插值计算每个骨骼的世界矩阵。</summary>
    public static class TheWorldModel
    {
        public static readonly int BoneCount = TheWorldModelData.Bones.Length;

        public static int FindAnimation(string name)
        {
            ModelAnimation[] anims = TheWorldModelData.Animations;
            for (int i = 0; i < anims.Length; i++)
            {
                if (anims[i].Name == name)
                {
                    return i;
                }
            }
            return -1;
        }

        public static float Ease(float u, int id)
        {
            if (u <= 0f)
            {
                return 0f;
            }
            if (u >= 1f)
            {
                return 1f;
            }
            switch (id)
            {
                case 1: return 1f - (float)Math.Cos(u * Math.PI * 0.5);
                case 2: return (float)Math.Sin(u * Math.PI * 0.5);
                case 3: return -(float)(Math.Cos(Math.PI * u) - 1.0) * 0.5f;
                case 4: return 1f - (float)Math.Sqrt(Math.Max(0.0, 1.0 - u * u));
                case 5: return (float)Math.Sqrt(Math.Max(0.0, 1.0 - (u - 1.0) * (u - 1.0)));
                case 6:
                {
                    const float c1 = 1.70158f;
                    const float c3 = c1 + 1f;
                    return c3 * u * u * u - c1 * u * u;
                }
                case 7:
                {
                    const float c1 = 1.70158f;
                    const float c3 = c1 + 1f;
                    float v = u - 1f;
                    return 1f + c3 * v * v * v + c1 * v * v;
                }
                case 8:
                {
                    const float c1 = 1.70158f;
                    const float c2 = c1 * 1.525f;
                    if (u < 0.5f)
                    {
                        float v = 2f * u;
                        return (v * v * ((c2 + 1f) * v - c2)) * 0.5f;
                    }
                    else
                    {
                        float v = 2f * u - 2f;
                        return (v * v * ((c2 + 1f) * v + c2) + 2f) * 0.5f;
                    }
                }
                case 9: return 1f - (float)Math.Pow(2.0, -10.0 * u);
                case 10: return 1f - (1f - u) * (1f - u);
                case 11: return 1f - (1f - u) * (1f - u) * (1f - u);
                default: return u;
            }
        }

        static Vector3 Sample(ModelChannel channel, float t, Vector3 fallback)
        {
            ModelKey[] keys = channel.Keys;
            if (keys == null || keys.Length == 0)
            {
                return fallback;
            }
            if (t <= keys[0].Time)
            {
                return keys[0].Value;
            }
            int last = keys.Length - 1;
            if (t >= keys[last].Time)
            {
                return keys[last].Value;
            }
            for (int i = 0; i < last; i++)
            {
                ModelKey a = keys[i];
                ModelKey b = keys[i + 1];
                if (t >= a.Time && t <= b.Time)
                {
                    float span = b.Time - a.Time;
                    if (span < 1e-6f)
                    {
                        return a.Value;
                    }
                    float u = (t - a.Time) / span;
                    float e = Ease(u, a.Easing);
                    return new Vector3(
                        a.Value.X + (b.Value.X - a.Value.X) * e,
                        a.Value.Y + (b.Value.Y - a.Value.Y) * e,
                        a.Value.Z + (b.Value.Z - a.Value.Z) * e);
                }
            }
            return keys[last].Value;
        }

        /// <summary>求值指定动画在 time（秒）时的全部骨骼世界矩阵（模型局部空间，单位=模型像素）。</summary>
        public static void Evaluate(int animIndex, float time, Mat34[] world, Vector3[] rot, Vector3[] pos, Vector3[] scl)
        {
            ModelBone[] bones = TheWorldModelData.Bones;
            for (int i = 0; i < bones.Length; i++)
            {
                rot[i] = bones[i].RestRotation;
                pos[i] = Vector3.Zero;
                scl[i] = Vector3.One;
            }
            if (animIndex >= 0 && animIndex < TheWorldModelData.Animations.Length)
            {
                ModelAnimation anim = TheWorldModelData.Animations[animIndex];
                float t = time;
                if (anim.Loop && anim.Length > 0f)
                {
                    t = t % anim.Length;
                    if (t < 0f)
                    {
                        t += anim.Length;
                    }
                }
                else if (t < 0f)
                {
                    t = 0f;
                }
                else if (t > anim.Length)
                {
                    t = anim.Length;
                }
                for (int i = 0; i < anim.Bones.Length; i++)
                {
                    ModelBoneAnim ba = anim.Bones[i];
                    if (ba.Bone < 0 || ba.Bone >= bones.Length)
                    {
                        continue;
                    }
                    if (ba.Rotation != null)
                    {
                        rot[ba.Bone] += Sample(ba.Rotation, t, Vector3.Zero);
                    }
                    if (ba.Position != null)
                    {
                        pos[ba.Bone] = Sample(ba.Position, t, Vector3.Zero);
                    }
                    if (ba.Scale != null)
                    {
                        scl[ba.Bone] = Sample(ba.Scale, t, Vector3.One);
                    }
                }
            }
            for (int i = 0; i < bones.Length; i++)
            {
                Vector3 pivot = bones[i].Pivot;
                Mat34 m = Mat34.Translation(pivot + pos[i]);
                m = Mat34.Mul(m, Mat34.RotEuler(rot[i]));
                m = Mat34.Mul(m, Mat34.Scale(scl[i]));
                m = Mat34.Mul(m, Mat34.Translation(-pivot));
                int parent = bones[i].Parent;
                if (parent >= 0)
                {
                    m = Mat34.Mul(world[parent], m);
                }
                world[i] = m;
            }
        }
    }
}
