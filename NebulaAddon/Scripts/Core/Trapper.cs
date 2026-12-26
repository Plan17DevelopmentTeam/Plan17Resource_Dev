using Nebula.Roles.Complex;
using Nebula.Game.Statistics;
using Virial;
using Virial.Assignable;
using Virial.Configuration;
using Virial.Events.Game;
using Virial.Events.Game.Meeting;
using Virial.Game;
using Vector2 = UnityEngine.Vector2;

namespace Plana.Core;


public static class TrapperSystem
{
    private static SpriteLoader?[] buttonSprites = [
        NebulaResourceTextureLoader.FromResource("Nebula.Resources.Buttons.AccelTrapButton.png",115f),
        NebulaResourceTextureLoader.FromResource("Nebula.Resources.Buttons.DecelTrapButton.png",115f),
        NebulaResourceTextureLoader.FromResource("Nebula.Resources.Buttons.CommTrapButton.png",115f),
        NebulaResourceTextureLoader.FromResource("Nebula.Resources.Buttons.KillTrapButton.png",115f),
        null
    ];

    private const int AccelTrapId = 0;
    private const int DecelTrapId = 1;
    private const int CommTrapId = 2;
    private const int KillTrapId = 3;
    public static void OnActivated(IPlayerAbility myRole, bool isEvil,  ValueTuple<int, int>[] buttonVariation)
    {
        var trapMyRole = myRole as Trapper.ITrapperAbility;
        Vector2? pos = null;
        int buttonIndex = 0;
        var placeButton = NebulaAPI.Modules.EffectButton(myRole, myRole.MyPlayer, Virial.Compat.VirtualKeyInput.Ability, "trapper.place",
            Trapper.PlaceCoolDownOption, Trapper.PlaceDurationOption, "place", buttonSprites[buttonVariation[0].Item1]!, 
            _ => trapMyRole.LeftCost >= buttonVariation[buttonIndex].Item2, _ => trapMyRole.LeftCost> 0).SetAsUsurpableButton(trapMyRole);
        placeButton.BindSubKey(Virial.Compat.VirtualKeyInput.AidAction, "trapper.switch", true);
        int iconVariation = isEvil ? 0 : 3;
        placeButton.ShowUsesIcon(iconVariation, trapMyRole.LeftCost.ToString());
        placeButton.OnEffectStart = (button) =>
        {
            float duration = Trapper.PlaceDurationOption;
            NebulaAsset.PlaySE(duration < 3f ? NebulaAudioClip.Trapper2s : NebulaAudioClip.Trapper3s);

            pos = (Vector2)myRole.MyPlayer.TruePosition + new Vector2(0f, 0.085f);
            myRole.MyPlayer.GainSpeedAttribute(0f, duration, false, 10);
        };
        placeButton.OnEffectEnd = (button) => 
        {
            NebulaGameManager.Instance?.RpcDoGameAction(myRole.MyPlayer, myRole.MyPlayer.Position, myRole.MyPlayer.IsImpostor ? Trapper.EvilTrapPlacementAction : Trapper.NiceTrapPlacementAction);
            placeButton.StartCoolDown();
            var placed= Trapper.Trap.GenerateTrap(buttonVariation[buttonIndex].Item1, pos!.Value, myRole.MyPlayer.PlayerId);
            Trapper.RpcPlaceTrap.Invoke(new ValueTuple<int, int, global::Virial.Compat.Vector2>(placed.ObjectId, buttonVariation[buttonIndex].Item1, pos.Value));
            Trapper.RpcSyncCost.Invoke(new ValueTuple<int, int>(trapMyRole.AbilityId, trapMyRole.LeftCost - buttonVariation[buttonIndex].Item2));
            if (!PatchManager.PlaceTrapNoMeetingStart)
            {
                PublishTraps(trapMyRole.AbilityId);
                //localTraps.Add(lTrap);
            }
            /*else
            {

                /*var Trap=NebulaSyncObject.RpcInstantiate(Trapper.Trap.MyTag, [lTrap.TypeId, lTrap.Position.x, lTrap.Position.y])?.SyncObject as Trapper.Trap;
                Trap?.SetAsOwner();
                NebulaSyncObject.LocalDestroy(lTrap.ObjectId);
                if (Trap?.TypeId is CommTrapId or KillTrapId)
                {
                    specialTraps?.Add(Trap!);
                }
            }*/
            button.UpdateUsesIcon(trapMyRole.LeftCost.ToString());
            GameStatsEntry placeStats = Trapper.GetPlaceStats(isEvil, buttonVariation[buttonIndex].Item1);
            if (placeStats!=null)
            {
                placeStats.Progress();
            }
            //leftCost -= buttonVariation[buttonIndex].cost;
            //button.UpdateUsesIcon(leftCost.ToString());

            if (Trapper.KillTrapSoundDistanceOption > 0f)
            {
                if (buttonVariation[buttonIndex].Item1 == KillTrapId) NebulaAsset.RpcPlaySE.Invoke((NebulaAudioClip.TrapperKillTrap,GamePlayer.LocalPlayer.Position, Trapper.KillTrapSoundDistanceOption * 0.6f, Trapper.KillTrapSoundDistanceOption));
            }

            if (isEvil && buttonVariation[buttonIndex].Item1 == DecelTrapId)
                new StaticAchievementToken("evilTrapper.common1");
            if (!isEvil && buttonVariation[buttonIndex].Item1 == AccelTrapId)
                new StaticAchievementToken("niceTrapper.common1");

        };
        ButtonEffect.SetAidAction(placeButton, myRole, trapMyRole, myRole.MyPlayer, delegate
        {
            if (placeButton.IsInEffect)
            {
                return;
            }
            buttonIndex = (buttonIndex + 1) % buttonVariation.Length;
            placeButton.SetImage(buttonSprites[buttonVariation[buttonIndex].Item1]);
        }, null, null, "mobile.switch");
    }

    /*public static void OnMeetingStart(List<Trapper.Trap> localTraps, List<Trapper.Trap>? specialTraps)
    {
        foreach (var lTrap in localTraps)
        {
            var gTrap = NebulaSyncObject.RpcInstantiate(Trapper.Trap.MyTag, [lTrap.TypeId, lTrap.Position.x, lTrap.Position.y])?.SyncObject as Trapper.Trap;
            gTrap?.SetAmOwner();
            NebulaSyncObject.LocalDestroy(lTrap.ObjectId);
            if (gTrap?.TypeId is KillTrapId or CommTrapId) specialTraps?.Add(gTrap!);
        }
        localTraps.Clear();
    }*/
    public static void PublishTraps(int abilityId)
    {
        int[] ids = (from t in GetTraps(abilityId)
                     where !t.Published
                     select t.ObjectId).ToArray<int>();
        if (ids.Length != 0)
        {
            Trapper.RpcPublishTraps.Invoke(ids);
        }
    }
    public static IEnumerable<Trapper.Trap> GetTraps(int abilityId)
    {
        return NebulaSyncObject.GetObjects<Trapper.Trap>("TrapGlobal").Where<Trapper.Trap>(delegate (Trapper.Trap t)
        {
            int? ownerAbilityId = t.OwnerAbilityId;
            int abilityId2 = abilityId;
            return (ownerAbilityId.GetValueOrDefault() == abilityId2) & (ownerAbilityId != null);
        });
    }
    public static IEnumerable<Trapper.Trap> GetActiveTraps(int abilityId, int typeId)
    {
        return from t in GetTraps(abilityId)
               where t.Published && !t.IsUsed && t.TypeId == typeId
               select t;
    }
    public static void OnInactivated(List<Trapper.Trap> localTraps, List<Trapper.Trap>? specialTraps)
    {
        foreach (var lTrap in localTraps) NebulaSyncObject.LocalDestroy(lTrap.ObjectId);
        foreach (var sTrap in specialTraps ?? []) NebulaSyncObject.LocalDestroy(sTrap.ObjectId);
        localTraps.Clear();
        specialTraps?.Clear();
    }
}
public class NebulaResourceTextureLoader : ITextureLoader, IManageableAsset
{
    public static SpriteLoader FromResource(string address, float pixels)
    {
        return new SpriteLoader(new NebulaResourceTextureLoader(address), pixels);
    }
    public NebulaResourceTextureLoader(string address)
    {
        this.address = address;
    }
    public static Texture2D LoadTextureFromResources(string path)
    {
        Texture2D texture = new Texture2D(2, 2, TextureFormat.ARGB32, false);
        Stream stream = typeof(NebulaManager).Assembly.GetManifestResourceStream(path);
        if (stream == null)
        {
            return null;
        }
        byte[] byteTexture = new byte[stream.Length];
        stream.Read(byteTexture, 0, (int)stream.Length);
        GraphicsHelper.LoadImage(texture, byteTexture, true);
        return texture;
    }
    public Texture2D GetTexture()
    {
        if (!this.texture)
        {
            this.texture = LoadTextureFromResources(this.address);
        }
        return this.texture;
    }

    public System.Collections.IEnumerator LoadAsset()
    {
        if (!this.texture)
        {
            this.texture = GetTexture();
            yield break;
        }
        UnityEngine.Object.Destroy(texture);
        yield break;
    }

    public void UnloadAsset()
    {
        if (this.texture)
        {
            UnityEngine.Object.Destroy(this.texture);
        }
    }

    public void MarkAsUnloadAsset()
    {
    }
    private string address;
    private Texture2D texture;
}