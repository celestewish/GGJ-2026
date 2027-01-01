using UnityEngine;
using UnityEngine.InputSystem;

// One player's controls. Presses are counted so a lost packet can't lose a punch.
public struct PlayerCommand
{
    public Vector2 move;
    public Vector2 look;
    public byte attacks;
    public byte specials;
}

// Online there is one player per computer, on whichever of mouse/keyboard or gamepad they touched last
public class OnlineInput
{
    private readonly InputActionAsset actions;
    private readonly InputAction move;
    private readonly InputAction look;
    private readonly InputAction attack;
    private readonly InputAction special;

    private Gamepad pad;
    private PlayerCommand command;

    public OnlineInput(InputActionAsset source)
    {
        actions = Object.Instantiate(source);
        InputActionMap map = actions.FindActionMap("Player", true);
        move = map.FindAction("Move", true);
        look = map.FindAction("Look", true);
        attack = map.FindAction("Attack", true);
        special = map.FindAction("Special", true);

        pad = Keyboard.current == null ? Gamepad.current : null;
        UseDevice(pad);
        map.Enable();
    }

    public void Dispose()
    {
        actions.Disable();
        Object.Destroy(actions);
    }

    // Call once per frame
    public PlayerCommand Read(CharacterParentClass character)
    {
        PickDevice();

        command.move = Vector2.ClampMagnitude(move.ReadValue<Vector2>(), 1f);
        if (attack.WasPressedThisFrame()) command.attacks++;
        if (special.WasPressedThisFrame()) command.specials++;

        Vector2 aim = look.ReadValue<Vector2>();
        if (pad != null)
        {
            command.look = aim.normalized;
        }
        else if (character != null && Camera.main != null)
        {
            Vector2 mouse = Camera.main.ScreenToWorldPoint(aim);
            command.look = (mouse - (Vector2)character.transform.position).normalized;
        }

        return command;
    }

    private void PickDevice()
    {
        foreach (Gamepad candidate in Gamepad.all)
        {
            if (candidate != pad && (candidate.leftStick.magnitude > 0.3f || candidate.rightStick.magnitude > 0.3f
                || candidate.leftTrigger.isPressed || candidate.rightTrigger.isPressed))
            {
                pad = candidate;
                UseDevice(pad);
                return;
            }
        }

        bool keyboardUsed = Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
        bool mouseUsed = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        if (pad != null && (keyboardUsed || mouseUsed))
        {
            pad = null;
            UseDevice(null);
        }
    }

    private void UseDevice(Gamepad gamepad)
    {
        if (gamepad != null)
        {
            actions.devices = new InputDevice[] { gamepad };
        }
        else if (Keyboard.current != null && Mouse.current != null)
        {
            actions.devices = new InputDevice[] { Keyboard.current, Mouse.current };
        }
    }
}
