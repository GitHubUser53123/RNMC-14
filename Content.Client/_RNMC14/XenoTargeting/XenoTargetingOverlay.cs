using System.Numerics;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RNMC14.XenoTargeting;
using Content.Shared.Ghost;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._RNMC14.XenoTargeting;

public sealed class XenoTargetingOverlay : Overlay
{
    private static readonly SpriteSpecifier KillSignSprite = new SpriteSpecifier.Rsi(new ResPath("/Textures/Objects/Misc/killsign.rsi"), "sign");
    private static readonly SpriteSpecifier LowerPrioritySprite = new SpriteSpecifier.Rsi(new ResPath("/Textures/_RNMC14/Actions/xenolowerpriority.rsi"), "sign");

    [Dependency] private readonly IEntityManager _entity = default!;
    [Dependency] private readonly IPlayerManager _players = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private SpriteSystem _sprite = default!;
    private TransformSystem _transform = default!;
    private EntityQuery<TransformComponent> _xformQuery;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public XenoTargetingOverlay()
    {
        IoCManager.InjectDependencies(this);

        _sprite = _entity.System<SpriteSystem>();
        _transform = _entity.System<TransformSystem>();
        _xformQuery = _entity.GetEntityQuery<TransformComponent>();

        ZIndex = (int)global::Content.Shared.DrawDepth.DrawDepth.Overlays;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var local = _players.LocalEntity;
        if (!(_entity.HasComponent<GhostComponent>(local) || _entity.HasComponent<XenoComponent>(local)))
            return;

        var texture = _sprite.GetFrame(KillSignSprite, _timing.CurTime);
        var texSize = texture.Size / EyeManager.PixelsPerMeter;

        DrawMarked<XenoForcedTargetComponent>(in args, texture, texSize);
        DrawMarked<XenoPriorityTargetComponent>(in args, texture, texSize);

        var lowerTexture = _sprite.GetFrame(LowerPrioritySprite, _timing.CurTime);
        var lowerTexSize = lowerTexture.Size / EyeManager.PixelsPerMeter;

        DrawMarked<XenoIgnoredTargetComponent>(in args, lowerTexture, lowerTexSize);
    }

    private void DrawMarked<T>(in OverlayDrawArgs args, Texture texture, Vector2 texSize)
        where T : IComponent
    {
        var query = _entity.AllEntityQueryEnumerator<T, TransformComponent, SpriteComponent>();
        var handle = args.WorldHandle;

        while (query.MoveNext(out var uid, out _, out var xform, out var sprite))
        {
            if (xform.MapID != args.MapId)
                continue;

            var worldPos = _transform.GetWorldPosition(xform, _xformQuery);
            var bound = _sprite.GetLocalBounds((uid, sprite));

            var position = new Vector2(
                worldPos.X + bound.Center.X - texSize.X / 2f,
                worldPos.Y + bound.Top + 0.15f);

            if (!Box2.FromDimensions(position, texSize).Intersects(args.WorldAABB))
                continue;

            handle.DrawTexture(texture, position);
        }
    }
}
