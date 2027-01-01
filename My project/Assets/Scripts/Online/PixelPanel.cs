using UnityEngine;
using UnityEngine.UI;

// A blank version of the menu's orange buttons
public class PixelPanel : MaskableGraphic
{
    private static readonly Color Edge = new Color32(0xB5, 0x52, 0x1E, 0xFF);
    private static readonly Color Shade = new Color32(0xCF, 0x76, 0x29, 0xFF);
    private static readonly Color Face = new Color32(0xF2, 0xA6, 0x3B, 0xFF);
    private static readonly Color Shine = new Color32(0xFF, 0xC8, 0x6B, 0xFF);

    private const float Step = 5f;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;

        // Two overlapping blocks leave the corners stepped
        Block(mesh, rect, Step, 0f, Edge);
        Block(mesh, rect, 0f, Step, Edge);
        Block(mesh, rect, Step * 2f, Step, Shade);
        Block(mesh, rect, Step, Step * 2f, Shade);

        Rect face = new Rect(rect.xMin + Step * 2f, rect.yMin + Step * 3f, rect.width - Step * 4f, rect.height - Step * 4f);
        PixelText.AddRect(mesh, face, Face * color);
        PixelText.AddRect(mesh, new Rect(face.xMin + Step, face.yMax - Step, face.width - Step * 2f, Step), Shine * color);
    }

    private void Block(VertexHelper mesh, Rect rect, float insetX, float insetY, Color tint)
    {
        PixelText.AddRect(mesh, new Rect(rect.xMin + insetX, rect.yMin + insetY, rect.width - insetX * 2f, rect.height - insetY * 2f), tint * color);
    }
}
