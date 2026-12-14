# Make a player model pack

Work in a separate directory with meshes, textures and animations you have permission to use. The player reads a pack locally. Only an identifier travels to the server. Your pack remains outside git, the Unity Resources folders and the installer.

## 1. Rig and export the body

In Blender, use metres, apply object scale and rotation before binding and create a humanoid skeleton. Put Spine and both legs under Hips. Include the neck, head, shoulder, arm, forearm, hand, leg, foot and toe joints on both sides. Paint and normalize weights and test elbows, knees and shoulders in a walking pose. Use unique joint names matching the array below. The retargeter maps the original skeleton to those names. Keep the model centered with its feet on the ground, facing the same way as the original character.

Export the selected armature and skinned meshes as glTF 2.0 **GLB**, with skinning, normals, UVs and embedded textures. Keep a single main scene. The game supplies its animations. Use an opaque or MASK material for the first test. Keep the name of the body renderer distinct from hair and accessories. The current creation UI exposes the alternative female models. Start with that rig.

## 2. Create the manifest

Create a directory such as `Models/harbor-scout/` next to the executable. Put your own `Base.glb` and UTF-8 `model.json` in it. The example below describes the format only.

```json
{
  "format": 1,
  "id": "harbor-scout",
  "name": "Harbor Scout",
  "version": 1,
  "sex": "female",
  "model": "Base.glb",
  "scale": 1.0,
  "bodyMeshes": "^Body$",
  "locks": ["face", "hairColor", "hair"],
  "slotJoints": [
    "Hips", "Hips", "Hips", "Spine",
    "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase",
    "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase",
    "Spine1", "Spine2", "Neck", "Head",
    "LeftShoulder", "LeftArm", "LeftForeArm", "LeftHand", "LeftHandMiddle2",
    "RightShoulder", "RightArm", "RightForeArm", "RightHand", "RightHandMiddle2"
  ]
}
```

Choose a stable ID of 1–32 lowercase ASCII letters, digits, hyphens or underscores. The array must contain exactly 26 names. Its repeated Hips entries occupy distinct native slots. Slot 15 drives the hat. Adjust `hatOffset` as [right, up, forward] in metres if a hat clips. For rigs with extra cloth joints use a `costumeJoints` filename listing one joint per line. Those indices start at 26. You can point `CharacterPacksPath` in openvco.json at other parent folders separated by semicolons. The first matching ID wins.

## 3. Fit at least one outfit

A GLB and manifest make the pack discoverable. To show it on a dressed character, make a fitted mesh for every skinned garment part of that outfit. The engine deliberately falls back to the original character when any required fit is missing or incompatible. Use your own installed game files locally.

1. Find the numeric BodyType for the equipment you want to test. Trace its part models through the original object INI. Use the server repo’s OpenVCO.Formats mesh readers to inspect the stock geometry. Preserve each part's original material order and submesh count.
2. Fit the garment to the body in the same rest pose and coordinate system. Adjust cloth clearance. Keep the original material UV assignments. Transfer weights to the mapped bones, normalize and limit to four influences per vertex. Triangulate. Split vertices at normal and UV seams.
3. For each original model write `Outfits/<BodyType>/<model filename without extension>.bytes`. Use the little-endian FIT1 layout below. A SHA-256 mismatch indicates the wrong source version. Generate the fit again against the actual installed file.
4. For the first test use a body renderer matching bodyMeshes. Test visibility at cuffs and collars. Optional Exposed.bytes and exposureMeshes allow a more detailed cutout. The active reader in the links below defines the data format. Hats and handheld items keep their original sockets.

| Sequence | Binary contents |
| --- | --- |
| Header | Four ASCII bytes FIT1, 32 raw SHA-256 bytes of the source model, signed 32-bit submesh count |
| Per submesh | Two signed 32-bit integers for vertex count N and triangle count T |
| Vertex records | N groups of eight float32 values, position XYZ, normal XYZ, UV |
| Bone indices | 4 × N unsigned bytes in vertex order, including padding entries |
| Bone weights | 4 × N float32 values in the same order |
| Triangles | 3 × T signed 32-bit indices, local to the current submesh |

## 4. Verify

Restart the player after installing the folder. Select the matching rig and choose the pack in **Model** during creation. Try idle, run, attack, turn and camera close-up. Change hats and outfits, test shadow and hair transparency, then switch to an outfit with no fit to confirm the fallback. Other players see the original model unless they install the same pack. Search the player log for “character pack” if it fails. Check the ID, case-sensitive paths, joint array length, character sex, maximum active avatars and source hash.

Implementation references include [manifest and loader](../Assets/OpenVCO/Runtime/Rendering/CharacterPacks.cs), [rig mapping](../Assets/OpenVCO/Runtime/Game/PlayerRigRetarget.cs) and [outfit reader](../Assets/OpenVCO/Runtime/World/PackAvatar.cs). Keep game-derived fits private unless you have permission to distribute them.
