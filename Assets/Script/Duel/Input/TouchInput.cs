using UnityEngine;

namespace AOG.Duel
{
    public sealed class TouchInput : InputSource
    {
        private bool leftHeld;
        private bool rightHeld;
        private readonly bool[] skillPressed = new bool[5];

        public void SetLeftHeld(bool held) => leftHeld = held;
        public void SetRightHeld(bool held) => rightHeld = held;
        public bool IsMoveHeld => leftHeld || rightHeld;
        public void PressDash() { }
        public void PressShield() { }

        public bool TryPeekSkill(out int slot)
        {
            for (int i = 0; i < skillPressed.Length; i++)
            {
                if (skillPressed[i])
                {
                    slot = i;
                    return true;
                }
            }
            slot = -1;
            return false;
        }

        public void PressSkill(int slot)
        {
            if (slot >= 0 && slot < skillPressed.Length)
            {
                skillPressed[slot] = true;
            }
        }

        public override InputCmd ReadCommand()
        {
            var command = new InputCmd
            {
                Move = (rightHeld ? 1f : 0f) - (leftHeld ? 1f : 0f),
                DashPressed = false,
                ShieldPressed = false,
                Skill1Pressed = skillPressed[0],
                Skill2Pressed = skillPressed[1],
                Skill3Pressed = skillPressed[2],
                Skill4Pressed = skillPressed[3],
                Skill5Pressed = skillPressed[4]
            };

            for (int i = 0; i < skillPressed.Length; i++)
            {
                skillPressed[i] = false;
            }

            return command;
        }
    }
}
