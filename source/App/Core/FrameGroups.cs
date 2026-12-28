namespace VanityStudio.Core;

public enum FramePart { Whole, Torso, Shoulders, FrontArm, BackArm }

public enum FramePose { Stand, Walk, Jump, Swing, Reach }

public static class FrameGroups
{
    public static FramePart PartOf(Layer layer, Cell c)
    {
        if (layer != Layer.Body) return FramePart.Whole;
        if (c.Col < 2) return c.Row % 2 == 0 ? FramePart.Torso : FramePart.Shoulders;
        return Poser.IsBackArm(c) ? FramePart.BackArm : FramePart.FrontArm;
    }

    public static FramePose PoseOf(Layer layer, Cell c)
    {
        if (layer != Layer.Body)
            return c.Row switch { 0 => FramePose.Stand, <= 4 => FramePose.Swing, BodyFrames.JumpFrame => FramePose.Jump, _ => FramePose.Walk };
        if (c.Col < 2) return FramePose.Stand;
        if (c.Col >= 7) return FramePose.Reach;
        if (c.Row % 2 == 0) return c.Col == 2 ? FramePose.Stand : FramePose.Swing;
        return c.Col == 2 ? FramePose.Jump : FramePose.Walk;
    }

    public static string Name(Layer layer, Cell c)
    {
        if (layer != Layer.Body)
            return c.Row switch { 0 => "ยืน", <= 4 => $"ฟัน {c.Row}", BodyFrames.JumpFrame => "กระโดด", _ => $"เดิน {c.Row - 5}" };
        if (c.Col < 2)
        {
            string who = c.Row >= 2 ? "หญิง" : "ชาย";
            if (c.Row % 2 == 1) return $"{(c.Col == 0 ? "หน้า" : "หลัง")} {who}";
            return $"{(c.Col == 0 ? "ปกติ" : "กระโดด")} {who}";
        }
        return PoseOf(layer, c) switch
        {
            FramePose.Stand => "ยืน",
            FramePose.Jump => "กระโดด",
            FramePose.Swing => $"ฟัน {c.Col - 2}",
            FramePose.Walk => $"เดิน {c.Col - 2}",
            _ => $"ยื่น {c.Row + 1}",
        };
    }

    public static string Label(FramePart part) => part switch
    {
        FramePart.Torso => "ตัว",
        FramePart.Shoulders => "ไหล่",
        FramePart.FrontArm => "แขนหน้า",
        FramePart.BackArm => "แขนหลัง",
        _ => "",
    };

    public static string Label(FramePose pose) => pose switch
    {
        FramePose.Stand => "ยืน",
        FramePose.Walk => "เดิน",
        FramePose.Jump => "กระโดด",
        FramePose.Swing => "ฟัน",
        _ => "ยื่น",
    };
}
