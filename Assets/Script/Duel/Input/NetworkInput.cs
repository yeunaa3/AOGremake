using UnityEngine;

namespace AOG.Duel
{
    /// <summary>
    /// Nguồn điều khiển cho nhân vật đối thủ trong PVP Online: không đọc phím/cảm ứng mà nhận lệnh
    /// (hướng di chuyển, chiêu vừa bấm) do máy đối thủ gửi qua mạng.
    /// </summary>
    public sealed class NetworkInput : InputSource
    {
        private float move;
        private readonly bool[] skillPressed = new bool[5];

        public void SetMove(float value) => move = Mathf.Clamp(value, -1f, 1f);
        public float Move => move;

        public void PressSkill(int slot)
        {
            if (slot >= 0 && slot < skillPressed.Length)
            {
                skillPressed[slot] = true;
            }
        }

        public void ClearAll()
        {
            move = 0f;
            for (int i = 0; i < skillPressed.Length; i++) skillPressed[i] = false;
        }

        public override InputCmd ReadCommand()
        {
            var command = new InputCmd
            {
                Move = move,
                Skill1Pressed = skillPressed[0],
                Skill2Pressed = skillPressed[1],
                Skill3Pressed = skillPressed[2],
                Skill4Pressed = skillPressed[3],
                Skill5Pressed = skillPressed[4]
            };

            for (int i = 0; i < skillPressed.Length; i++) skillPressed[i] = false;
            return command;
        }
    }
}
