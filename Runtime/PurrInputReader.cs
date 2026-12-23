using UnityEngine;
#if PURR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
#endif

namespace PurrNet.Cheetah.Unity
{
    // What Unity's input says this frame, as a window of Purr's own would say
    // it (PurrEmbedInput): Purr latches presses and adds up movement itself.
    // Reads the Input System where the project uses it, else the Input Manager.
    public static class PurrInputReader
    {
        // Purr's keys, in its keyboard's order (purr/devices.h, PURR_KEYBOARD_KEYS): Unity Input System names in camelCase.
        public static readonly string[] Keys =
        {
            "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m",
            "n", "o", "p", "q", "r", "s", "t", "u", "v", "w", "x", "y", "z",
            "digit0", "digit1", "digit2", "digit3", "digit4", "digit5", "digit6", "digit7", "digit8", "digit9",
            "space", "enter", "escape", "tab", "backspace",
            "insert", "delete", "home", "end", "pageUp", "pageDown",
            "upArrow", "downArrow", "leftArrow", "rightArrow",
            "leftShift", "rightShift", "leftCtrl", "rightCtrl", "leftAlt", "rightAlt", "capsLock",
            "f1", "f2", "f3", "f4", "f5", "f6", "f7", "f8", "f9", "f10", "f11", "f12",
            "minus", "equals", "leftBracket", "rightBracket", "backslash",
            "semicolon", "quote", "comma", "period", "slash", "backquote",
            "numpad0", "numpad1", "numpad2", "numpad3", "numpad4", "numpad5", "numpad6", "numpad7", "numpad8", "numpad9",
            "numpadEnter", "numpadPlus", "numpadMinus", "numpadMultiply", "numpadDivide", "numpadPeriod",
        };

        // The embed's pad button (its bit, purr/devices.h's order) of each of the Input Manager's joystick buttons by
        // Unity's number: Unity numbers them as on the pad its defaults are written for (an Xbox pad on Windows), 6
        // Back and 7 Start, 8 and 9 the sticks pressed in, where the embed has the sticks at 6 and 7, Start at 8 and
        // Select (Back) at 9. The lowering reads `KeyCode.JoystickButton6` and "joystick button 6" as Select.
        internal static readonly int[] JoystickButtonBits = { 0, 1, 2, 3, 4, 5, 9, 8, 6, 7 };

        // The Input Manager's entries the runner reads a pad's sticks, triggers and d-pad by, where the project reads
        // input with it alone: Unity gives a joystick's axis only under a name its file has. The editor adds them to the
        // file itself (Editor/PurrJoystickAxes.cs: as it loads, as Play starts, before a player build, which carries
        // the file). Each is Unity's axis by its number, as Unity numbers
        // an Xbox pad's on Windows (Provisional: from memory of Unity's table, not seen with a pad), read as the part of
        // the embed's pad below: the sticks' Y down, as the embed has them.
        internal static readonly string[] JoystickAxisNames =
        {
            "Purr Joystick X Axis", "Purr Joystick Y Axis", "Purr Joystick 4th Axis", "Purr Joystick 5th Axis",
            "Purr Joystick 6th Axis", "Purr Joystick 7th Axis", "Purr Joystick 9th Axis", "Purr Joystick 10th Axis",
        };
        internal static readonly int[] JoystickAxisNumbers = { 0, 1, 3, 4, 5, 6, 8, 9 };
        internal static readonly string[] JoystickAxisParts =
        {
            "the left stick across", "the left stick down", "the right stick across", "the right stick down",
            "the d-pad across", "the d-pad up", "the left trigger", "the right trigger",
        };

        // Whether this runner reads the pad through the Input System, where the Input Manager's entries need nothing
        internal static readonly bool ReadsPadItself =
#if PURR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            true;
#else
            false;
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        // The Input Manager's KeyCode for each of Keys.
        static readonly KeyCode[] keyCodes =
        {
            KeyCode.A, KeyCode.B, KeyCode.C, KeyCode.D, KeyCode.E, KeyCode.F, KeyCode.G, KeyCode.H, KeyCode.I, KeyCode.J,
            KeyCode.K, KeyCode.L, KeyCode.M, KeyCode.N, KeyCode.O, KeyCode.P, KeyCode.Q, KeyCode.R, KeyCode.S, KeyCode.T,
            KeyCode.U, KeyCode.V, KeyCode.W, KeyCode.X, KeyCode.Y, KeyCode.Z,
            KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
            KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9,
            KeyCode.Space, KeyCode.Return, KeyCode.Escape, KeyCode.Tab, KeyCode.Backspace,
            KeyCode.Insert, KeyCode.Delete, KeyCode.Home, KeyCode.End, KeyCode.PageUp, KeyCode.PageDown,
            KeyCode.UpArrow, KeyCode.DownArrow, KeyCode.LeftArrow, KeyCode.RightArrow,
            KeyCode.LeftShift, KeyCode.RightShift, KeyCode.LeftControl, KeyCode.RightControl,
            KeyCode.LeftAlt, KeyCode.RightAlt, KeyCode.CapsLock,
            KeyCode.F1, KeyCode.F2, KeyCode.F3, KeyCode.F4, KeyCode.F5, KeyCode.F6,
            KeyCode.F7, KeyCode.F8, KeyCode.F9, KeyCode.F10, KeyCode.F11, KeyCode.F12,
            KeyCode.Minus, KeyCode.Equals, KeyCode.LeftBracket, KeyCode.RightBracket, KeyCode.Backslash,
            KeyCode.Semicolon, KeyCode.Quote, KeyCode.Comma, KeyCode.Period, KeyCode.Slash, KeyCode.BackQuote,
            KeyCode.Keypad0, KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4,
            KeyCode.Keypad5, KeyCode.Keypad6, KeyCode.Keypad7, KeyCode.Keypad8, KeyCode.Keypad9,
            KeyCode.KeypadEnter, KeyCode.KeypadPlus, KeyCode.KeypadMinus, KeyCode.KeypadMultiply,
            KeyCode.KeypadDivide, KeyCode.KeypadPeriod,
        };
#endif

#if PURR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        static Key[] inputSystemKeys;

        static Key[] InputSystemKeys()
        {
            if (inputSystemKeys != null) return inputSystemKeys;
            inputSystemKeys = new Key[Keys.Length];
            for (var i = 0; i < Keys.Length; i++)
            {
                var name = char.ToUpperInvariant(Keys[i][0]) + Keys[i].Substring(1);
                inputSystemKeys[i] = System.Enum.TryParse(name, out Key key) ? key : Key.None;
            }
            return inputSystemKeys;
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        static Vector2 lastMouse;
        static bool mouseSeen; // This Play: its first read has no last place to have moved from
#endif

        // Whether the Input Manager has a joystick. Unity makes a new array of the joysticks' names each time it is
        // asked and has no call that makes none, and the Input Manager says nothing as one comes or goes, so it is
        // asked only where one may have: as a game starts and as the application has the focus again (`joystickAsk`).
        // Between those a joystick is known by its first button held, which asks nothing; one taken away is known
        // the next time Unity is asked. `JoystickAsked` counts the times it was: internal for the project's tests,
        // which count what a frame allocates and count a frame that asked apart.
        internal static int JoystickAsked;
#if ENABLE_LEGACY_INPUT_MANAGER
        static bool joystick;
        static bool joystickAsk = true;
#endif
        static bool hearsFocus;

        // Which of JoystickAxisNames the project's Input Manager has, a bit each, asked once a joystick is known
        // and again after Unity is asked of the joysticks (-1 till then): Unity has no call that lists its names, and
        // throws for one it hasn't, so a project with no pad asks nothing
#if ENABLE_LEGACY_INPUT_MANAGER
        static int axesThere = -1;
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Started()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            joystick = false;
            joystickAsk = true;
            axesThere = -1;
            mouseSeen = false;
#endif
        }

        /// <summary>
        /// The entries of JoystickAxisNames that the project's Input Manager has, one bit each, or 0 if the project
        /// doesn't read input with it.
        /// </summary>
        internal static int JoystickAxesThere()
        {
            var there = 0;
#if ENABLE_LEGACY_INPUT_MANAGER
            for (var i = 0; i < JoystickAxisNames.Length; i++)
            {
                try
                {
                    Input.GetAxisRaw(JoystickAxisNames[i]);
                    there |= 1 << i;
                }
                catch (System.ArgumentException)
                {
                    // Not in the project's file: the part it is stays 0
                }
            }
#endif
            return there;
        }

        // Which devices there are may be otherwise from here on: Unity is asked in the next frame read
        internal static void DevicesMayHaveChanged()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            joystickAsk = true;
#endif
        }

        static void FocusChanged(bool focused)
        {
            if (focused) DevicesMayHaveChanged();
        }

        // This frame's input, for a screen of `logical` pixels at `scale` device pixels to one.
        public static unsafe void Read(ref PurrEmbedInput input, float scale)
        {
            input = default;
            if (!(scale > 0f)) scale = 1f;
            var height = Screen.height;
#if PURR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
            if (ReadInputSystem(ref input, scale, height)) return;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            ReadInputManager(ref input, scale, height);
#endif
        }

        static unsafe void Hold(ref PurrEmbedInput input, int key)
        {
            fixed (byte* keys = input.keys) keys[key >> 3] |= (byte)(1 << (key & 7));
        }

        static unsafe void Type(ref PurrEmbedInput input, string typed)
        {
            fixed (uint* text = input.text)
            {
                for (var i = 0; i < typed.Length && input.textCount < PurrEmbedInput.TextMax; i++)
                {
                    int c = typed[i];
                    if (char.IsHighSurrogate(typed[i]) && i + 1 < typed.Length && char.IsLowSurrogate(typed[i + 1]))
                    {
                        c = char.ConvertToUtf32(typed[i], typed[i + 1]);
                        i++;
                    }
                    if (c < 32 || c == 127) continue; // Enter, backspace and the like are keys
                    text[input.textCount++] = (uint)c;
                }
            }
        }

        static unsafe void Touch(ref PurrEmbedInput input, uint phase, int finger, Vector2 position, float scale, int height)
        {
            if (input.touchCount >= PurrEmbedInput.TouchMax) return;
            fixed (byte* bytes = input.touches)
            {
                var t = (PurrEmbedTouch*)bytes + input.touchCount++;
                t->phase = phase;
                t->source = (uint)finger;
                t->x = position.x / scale;
                t->y = (height - position.y) / scale;
            }
        }

        static void Mouse(ref PurrEmbedInput input, Vector2 position, Vector2 scroll, Vector2 locked, float scale, int height)
        {
            input.mouseX = position.x / scale;
            input.mouseY = (height - position.y) / scale;
            input.wheelX = scroll.x;
            input.wheelY = scroll.y;
            input.mouseLocked = (byte)(Cursor.lockState == CursorLockMode.Locked ? 1 : 0);
            input.movedX = locked.x / scale;
            input.movedY = -locked.y / scale;
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        static void ReadInputManager(ref PurrEmbedInput input, float scale, int height)
        {
            for (var i = 0; i < keyCodes.Length; i++)
            {
                if (Input.GetKey(keyCodes[i])) Hold(ref input, i);
            }
            Vector2 position = Input.mousePosition;
            var moved = mouseSeen ? position - lastMouse : Vector2.zero;
            lastMouse = position;
            mouseSeen = true;
            // Locked, the cursor stays: its movement is the mouse's own, in the Input Manager's units
            var locked = Cursor.lockState == CursorLockMode.Locked
                ? new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f
                : moved;
            Mouse(ref input, position, Input.mouseScrollDelta, locked, scale, height);
            for (var b = 0; b < 5; b++)
            {
                if (Input.GetMouseButton(b)) input.mouseButtons |= 1u << b;
            }
            Type(ref input, Input.inputString);
            input.touchscreen = (byte)(Input.touchSupported ? 1 : 0);
            for (var i = 0; i < Input.touchCount; i++)
            {
                var t = Input.GetTouch(i);
                if (t.phase == UnityEngine.TouchPhase.Stationary) continue;
                var phase = t.phase == UnityEngine.TouchPhase.Began ? 0u : t.phase == UnityEngine.TouchPhase.Moved ? 1u
                          : t.phase == UnityEngine.TouchPhase.Ended ? 2u : 3u;
                Touch(ref input, phase, t.fingerId, t.position, scale, height);
            }
            // The first gamepad, by the Input Manager's default joystick buttons, where it has one (`joystick`)
            if (!hearsFocus)
            {
                hearsFocus = true;
                Application.focusChanged += FocusChanged;
            }
            if (joystickAsk)
            {
                joystickAsk = false;
                JoystickAsked++;
                var names = Input.GetJoystickNames();
                joystick = names.Length > 0 && !string.IsNullOrEmpty(names[0]);
                axesThere = -1;
            }
            // With none known, its buttons are looked at in a frame where something is held (a joystick's buttons
            // are keys to the Input Manager): one held is a joystick
            if (!joystick && !Input.anyKey) return;
            for (var b = 0; b < 10; b++)
            {
                if (Input.GetKey(KeyCode.JoystickButton0 + b)) input.gamepadButtons |= 1u << JoystickButtonBits[b];
            }
            if (input.gamepadButtons != 0) joystick = true;
            input.gamepad = (byte)(joystick ? 1 : 0);
            // Its sticks, triggers and d-pad, by the runner's entries where the project's file has them
            if (!joystick) return;
            if (axesThere < 0) axesThere = JoystickAxesThere();
            if (axesThere == 0) return;
            input.leftX = JoystickAxis(0);
            input.leftY = JoystickAxis(1);
            input.rightX = JoystickAxis(2);
            input.rightY = JoystickAxis(3);
            var across = JoystickAxis(4);
            var up = JoystickAxis(5);
            input.leftTrigger = JoystickAxis(6);
            input.rightTrigger = JoystickAxis(7);
            if (up > 0.5f) input.gamepadButtons |= 1u << 10;
            if (up < -0.5f) input.gamepadButtons |= 1u << 11;
            if (across < -0.5f) input.gamepadButtons |= 1u << 12;
            if (across > 0.5f) input.gamepadButtons |= 1u << 13;
        }

        static float JoystickAxis(int i)
        {
            return (axesThere & (1 << i)) != 0 ? Input.GetAxisRaw(JoystickAxisNames[i]) : 0f;
        }
#endif

#if PURR_INPUT_SYSTEM && ENABLE_INPUT_SYSTEM
        static bool ReadInputSystem(ref PurrEmbedInput input, float scale, int height)
        {
            var keyboard = Keyboard.current;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var pad = Gamepad.current;
            var screen = Touchscreen.current;
            if (keyboard == null && mouse == null && pad == null && screen == null) return false;
            if (keyboard != null)
            {
                var keys = InputSystemKeys();
                for (var i = 0; i < keys.Length; i++)
                {
                    if (keys[i] != Key.None && keyboard[keys[i]].isPressed) Hold(ref input, i);
                }
            }
            if (typed.Length > 0)
            {
                Type(ref input, typed.ToString());
                typed.Clear();
            }
            ListenForText(keyboard);
            if (mouse != null)
            {
                var delta = mouse.delta.ReadValue();
                // A wheel's notch is 120 on some platforms: Purr's scroll is notches, as the Input Manager's
                var scroll = mouse.scroll.ReadValue();
                if (Mathf.Abs(scroll.y) >= 60f || Mathf.Abs(scroll.x) >= 60f) scroll /= 120f;
                Mouse(ref input, mouse.position.ReadValue(), scroll, delta, scale, height);
                if (mouse.leftButton.isPressed) input.mouseButtons |= 1u << 0;
                if (mouse.rightButton.isPressed) input.mouseButtons |= 1u << 1;
                if (mouse.middleButton.isPressed) input.mouseButtons |= 1u << 2;
                if (mouse.backButton.isPressed) input.mouseButtons |= 1u << 3;
                if (mouse.forwardButton.isPressed) input.mouseButtons |= 1u << 4;
            }
            if (pad != null)
            {
                input.gamepad = 1;
                var left = pad.leftStick.ReadValue();
                var right = pad.rightStick.ReadValue();
                input.leftX = left.x;
                input.leftY = -left.y;
                input.rightX = right.x;
                input.rightY = -right.y;
                input.leftTrigger = pad.leftTrigger.ReadValue();
                input.rightTrigger = pad.rightTrigger.ReadValue();
                // purr/devices.h's order
                if (pad.buttonSouth.isPressed) input.gamepadButtons |= 1u << 0;
                if (pad.buttonEast.isPressed) input.gamepadButtons |= 1u << 1;
                if (pad.buttonWest.isPressed) input.gamepadButtons |= 1u << 2;
                if (pad.buttonNorth.isPressed) input.gamepadButtons |= 1u << 3;
                if (pad.leftShoulder.isPressed) input.gamepadButtons |= 1u << 4;
                if (pad.rightShoulder.isPressed) input.gamepadButtons |= 1u << 5;
                if (pad.leftStickButton.isPressed) input.gamepadButtons |= 1u << 6;
                if (pad.rightStickButton.isPressed) input.gamepadButtons |= 1u << 7;
                if (pad.startButton.isPressed) input.gamepadButtons |= 1u << 8;
                if (pad.selectButton.isPressed) input.gamepadButtons |= 1u << 9;
                if (pad.dpad.up.isPressed) input.gamepadButtons |= 1u << 10;
                if (pad.dpad.down.isPressed) input.gamepadButtons |= 1u << 11;
                if (pad.dpad.left.isPressed) input.gamepadButtons |= 1u << 12;
                if (pad.dpad.right.isPressed) input.gamepadButtons |= 1u << 13;
            }
            if (screen != null)
            {
                input.touchscreen = 1;
                foreach (var touch in screen.touches)
                {
                    var phase = touch.phase.ReadValue();
                    uint purr;
                    switch (phase)
                    {
                        case UnityEngine.InputSystem.TouchPhase.Began: purr = 0; break;
                        case UnityEngine.InputSystem.TouchPhase.Moved: purr = 1; break;
                        case UnityEngine.InputSystem.TouchPhase.Ended: purr = 2; break;
                        case UnityEngine.InputSystem.TouchPhase.Canceled: purr = 3; break;
                        default: continue;
                    }
                    Touch(ref input, purr, touch.touchId.ReadValue(), touch.position.ReadValue(), scale, height);
                }
            }
            return true;
        }

        // Characters the keyboard typed since the last frame: the Input System hands them over as events.
        static readonly System.Text.StringBuilder typed = new System.Text.StringBuilder();
        static Keyboard listening;

        static void ListenForText(Keyboard keyboard)
        {
            if (keyboard == listening) return;
            if (listening != null) listening.onTextInput -= OnText;
            listening = keyboard;
            if (keyboard != null) keyboard.onTextInput += OnText;
        }

        static void OnText(char c)
        {
            typed.Append(c);
        }
#endif
    }
}
