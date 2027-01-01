using System;
using Unity.Netcode;
using UnityEngine;

// Everything a joining player's screen needs to draw one character
public struct CharacterState
{
    [Flags]
    public enum Flags : byte
    {
        Moving = 1,
        FacingLeft = 2,
        Attacking = 4,
        HitboxOn = 8,
        Visible = 16,
        Out = 32,
        Decoy = 64
    }

    public byte id;
    public byte mask;
    public Flags flags;
    public byte lives;
    public Vector2 position;
    public float angle;
    public float hitboxAngle;
    public float special;

    public bool Has(Flags flag) => (flags & flag) != 0;

    public void Write(FastBufferWriter writer)
    {
        writer.WriteValueSafe(id);
        writer.WriteValueSafe(mask);
        writer.WriteValueSafe((byte)flags);
        writer.WriteValueSafe(lives);
        writer.WriteValueSafe(position);
        writer.WriteValueSafe(angle);
        writer.WriteValueSafe(hitboxAngle);
        writer.WriteValueSafe(special);
    }

    public static CharacterState Read(FastBufferReader reader)
    {
        CharacterState state = new CharacterState();
        reader.ReadValueSafe(out state.id);
        reader.ReadValueSafe(out state.mask);
        reader.ReadValueSafe(out byte flags);
        state.flags = (Flags)flags;
        reader.ReadValueSafe(out state.lives);
        reader.ReadValueSafe(out state.position);
        reader.ReadValueSafe(out state.angle);
        reader.ReadValueSafe(out state.hitboxAngle);
        reader.ReadValueSafe(out state.special);
        return state;
    }

    public static CharacterState Blend(CharacterState from, CharacterState to, float t)
    {
        CharacterState state = t < 0.5f ? from : to;

        // A respawn is a jump, not a slide
        bool jumped = (to.position - from.position).sqrMagnitude > 4f;
        state.position = jumped ? state.position : Vector2.Lerp(from.position, to.position, t);
        state.angle = Mathf.LerpAngle(from.angle, to.angle, t);
        state.hitboxAngle = Mathf.LerpAngle(from.hitboxAngle, to.hitboxAngle, t);
        return state;
    }
}

public enum CharacterEffect : byte
{
    Swing, Special, Hit, Fall
}
