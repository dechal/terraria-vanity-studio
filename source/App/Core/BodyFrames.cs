namespace VanityStudio.Core;

public readonly record struct BodyPose(Cell FrontArm, Cell BackArm, Cell Torso, bool ShoulderOverArm, bool HideShoulders, int Bob);

public static class BodyFrames
{
    public const int Count = 20;
    public const int JumpFrame = 5;

    public static int Bob(int frame) => frame is 7 or 8 or 9 or 14 or 15 or 16 ? -1 : 0;

    public static BodyPose Get(int frame, bool male)
    {
        Cell arm = frame switch
        {
            0 => new(2, 0),
            1 => new(3, 0),
            2 => new(4, 0),
            3 => new(5, 0),
            4 => new(6, 0),
            5 => new(2, 1),
            7 or 8 or 9 or 10 => new(4, 1),
            14 or 17 => new(5, 1),
            15 or 16 => new(6, 1),
            _ => new(3, 1),
        };
        bool jump = frame == JumpFrame;
        return new BodyPose(arm, arm with { Row = arm.Row + 2 }, new Cell(jump ? 1 : 0, male ? 0 : 2), frame is not (1 or 2 or 5), jump, Bob(frame));
    }

    public static Cell FrontShoulder(bool male) => new(0, male ? 1 : 3);

    public static Cell BackShoulder(bool male) => new(1, male ? 1 : 3);

    public static int FrameShowing(Cell c)
    {
        for (int f = 0; f < Count; f++)
        {
            var p = Get(f, c.Row < 2);
            if (p.FrontArm == c || p.BackArm == c) return f;
        }
        return c.Col == 1 && c.Row is 0 or 2 ? JumpFrame : 0;
    }
}
