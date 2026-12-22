using UnityEngine;

/// <summary>
/// [새 게임+ 전용] 바람개비 전리품의 텔레포트. 숲과 마을에서 대시 대신 장애물을 넘어 순간이동한다.
/// 횟수·충전 시간은 대시 것을 그대로 쓰고, 착지 규칙은 NGPlusTeleportLanding에 있다.
///
/// 위치는 시작하는 순간 도착점으로 옮기고, 모습만 TeleportHideDuration 동안 숨긴다. 그래서 도착 칸을 처음부터 점유해
/// 그 자리에 나무가 돋지 않고, 도중에 열기를 맞거나 쓰러져도 늘 도착점에서 이어진다.
/// 어떤 이유로 끝나든 Exit에서 모습과 점유를 되돌린다.
/// </summary>
public class NGPlusTeleportState : CharacterState
{
    private readonly NGPlusTeleportLanding landing = new NGPlusTeleportLanding();
    private readonly System.Collections.Generic.List<SpriteRenderer> renderers = new System.Collections.Generic.List<SpriteRenderer>(16);
    // 투명하게 한 렌더러 하나와 되돌리는 데 필요한 것
    private struct HiddenRenderer
    {
        public SpriteRenderer Renderer;
        public int ColorID;
        public bool bHadBlock;
    }

    private static readonly int BodyColorID = Shader.PropertyToID("_Color");
    private static readonly int ShadowColorID = Shader.PropertyToID("_BaseColor");
    private readonly System.Collections.Generic.List<HiddenRenderer> hiddenRenderers = new System.Collections.Generic.List<HiddenRenderer>(16);
    private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
    private System.Action applyTransparentHandler;

    private VFX_NGPlusTeleport effect;
    private NGPlusVfxSet vfxSet;
    private AxeComponent axe;
    private Vector2 landingPosition;
    private Vector3Int currentReservedPos;
    private float timer;

    /// <summary>지금까지 텔레포트로 옮겨진 이동량의 합. 따라다니는 것(NGPlusTeleportLag)이 지난번에 본 값과의 차이만 쓴다.</summary>
    public Vector2 TeleportedTotal { get; private set; }

    /// <summary>
    /// 텔레포트를 시작한다. 내릴 곳이 없으면 횟수를 쓰지 않고 false. Character.TryStartDash가 대시와 같은 조건을 모두 확인한 뒤 부른다.
    /// </summary>
    /// <param name="_townTilemap">마을이면 마을 타일맵, 숲이면 null</param>
    public static bool TryStart(Character _character, ComponentCtx _ctx, DashCharge _charge, Vector2 _direction, int _tier, NGPlusVfxSet _vfxSet, ITilemapDataProvider _townTilemap)
    {
        NGPlusTeleportState state = _character.stateMachine.GetState<NGPlusTeleportState>();
        if (null == state)
        {
            state = new NGPlusTeleportState();
            state.Initialize(_character.stateMachine, _character, _ctx);
            _character.stateMachine.AddState(state);
        }

        if (false == state.landing.TryFind(_character, _ctx, _direction, GetTiles(_tier), _townTilemap, out Vector2 landingPosition)) return false;
        if (false == _charge.TryConsume()) return false;

        state.landingPosition = landingPosition;
        state.vfxSet = _vfxSet;
        _character.stateMachine.ChangeState<NGPlusTeleportState>();
        return true;
    }

    private static float GetTiles(int _tier)
    {
        return (3 <= _tier) ? NGPlusTuning.TeleportTilesTier3 : (2 == _tier) ? NGPlusTuning.TeleportTilesTier2 : NGPlusTuning.TeleportTilesTier1;
    }

    public override void Enter()
    {
        bActivated = true;
        timer = 0f;

        Vector3 from = character.transform.position;
        Vector3 to = new Vector3(landingPosition.x, landingPosition.y, from.z);

        // 연출은 옮기기 전에 시작한다(출발 자리의 모습을 그대로 남겨야 한다).
        if (null == effect) effect = VFX_NGPlusTeleport.Create(vfxSet);
        if (null != effect) effect.PlayDeparture(character, from, to, NGPlusTuning.TeleportHideDuration);
        Sound.Play(SoundID.SFXDashWoosh, to);

        character.rb.linearVelocity = Vector2.zero;
        character.bMoving = false;
        // 보간이 켜져 있어 물리 위치와 화면 위치를 함께 옮긴다. 한쪽만 옮기면 한 틱 동안 예전 자리로 끌린다.
        character.transform.position = to;
        character.rb.position = landingPosition;
        // 도는 부메랑+와 드론은 함께 옮기지 않는다. 있던 자리에서 날아와 따라붙는다.
        TeleportedTotal += (Vector2)(to - from);

        currentReservedPos = ctx.tilemapDataProvider.WorldToCell(to);
        ctx.pathfindGridProvider.Occupy(currentReservedPos);

        // 몸이 안 보이는 동안에는 도끼를 새로 휘두르지 않는다(대시와 같다). 이미 휘두르던 도끼는 타격까지 이어지고 궤적 그림만 지운다.
        if (null == axe) axe = character.GetComponentInChildren<AxeComponent>(true);
        if (null != axe)
        {
            axe.SetBlockedByDash(true);
            axe.StopSwingTrail();
        }

        HideBody();
    }

    public override void Exit()
    {
        bActivated = false;
        ctx.pathfindGridProvider.Release(currentReservedPos);
        character.rb.linearVelocity = Vector2.zero;
        // 버튼을 누르고 있었다면 다음 프레임에 이어서 휘두른다.
        if (null != axe) axe.SetBlockedByDash(false);
        ShowBody();
    }

    public override void Update()
    {
    }

    public override void FixedUpdate()
    {
        if (false == bActivated) return;

        character.rb.linearVelocity = Vector2.zero;
        timer += Time.fixedDeltaTime;
        if (timer < NGPlusTuning.TeleportHideDuration) return;

        if (null != effect) effect.PlayArrival(character.transform.position);
        character.PlayItemAcquireSpriteFlash();

        // 누르고 있던 방향키가 있으면 곧바로 이어서 달린다(DashState와 같다).
        if (false == character.inputManager.IsMovePaused && 0f != ctx.moveInput.sqrMagnitude) stateMachine.ChangeState<RunState>();
        else stateMachine.ChangeState<IdleState>();
    }

    // 몸(무기·얼굴·수면 반사 포함)과 그림자를 보이지 않게 한다. 렌더러의 켜짐·정렬·재질은 그대로 두고, 본편의 무적 깜빡임
    // (CharacterVisualComponent.SetInvulnerableHidden)처럼 속성 블록의 색 알파만 0으로 내린다.
    private void HideBody()
    {
        hiddenRenderers.Clear();
        CollectBranch(character.GetComponentInChildren<UnityEngine.Rendering.SortingGroup>(true), BodyColorID);
        CollectBranch(character.GetComponentInChildren<Shadow>(true), ShadowColorID);
        ApplyTransparent();
        // 숨은 사이 무적 깜빡임(Update)이 투명도를 다시 쓸 수 있어, 그 뒤인 LateUpdate마다 다시 넣는다.
        if (null == applyTransparentHandler) applyTransparentHandler = ApplyTransparent;
        if (null != effect) effect.LateTick = applyTransparentHandler;
    }

    // _part가 들어 있는 캐릭터 바로 아래 자식(Visuals, Shadow Visuals)의 렌더러를 모두 담는다.
    private void CollectBranch(Component _part, int _colorID)
    {
        if (null == _part || _part.transform == character.transform) return;

        Transform branch = _part.transform;
        while (null != branch.parent && branch.parent != character.transform) branch = branch.parent;

        branch.GetComponentsInChildren(true, renderers);
        for (int i = 0; i < renderers.Count; i++)
        {
            Material material = renderers[i].sharedMaterial;
            if (null == material || false == material.HasProperty(_colorID)) continue;

            hiddenRenderers.Add(new HiddenRenderer { Renderer = renderers[i], ColorID = _colorID, bHadBlock = renderers[i].HasPropertyBlock() });
        }
        renderers.Clear();
    }

    private void ApplyTransparent()
    {
        for (int i = 0; i < hiddenRenderers.Count; i++)
        {
            if (null != hiddenRenderers[i].Renderer) SetAlpha(hiddenRenderers[i], 0f);
        }
    }

    // 블록이 없던 렌더러는 다시 비우고, 있던 것은 색만 재질 값으로 되돌린다(플래시·용암 빛 값은 그대로 남는다).
    private void ShowBody()
    {
        if (null != effect) effect.LateTick = null;
        for (int i = 0; i < hiddenRenderers.Count; i++)
        {
            HiddenRenderer hidden = hiddenRenderers[i];
            if (null == hidden.Renderer) continue;

            if (true == hidden.bHadBlock) SetAlpha(hidden, 1f);
            else hidden.Renderer.SetPropertyBlock(null);
        }
        hiddenRenderers.Clear();
    }

    private void SetAlpha(HiddenRenderer _hidden, float _alphaMul)
    {
        Color color = _hidden.Renderer.sharedMaterial.GetColor(_hidden.ColorID);
        color.a *= _alphaMul;
        _hidden.Renderer.GetPropertyBlock(block);
        block.SetColor(_hidden.ColorID, color);
        _hidden.Renderer.SetPropertyBlock(block);
    }

    protected override void SubscribeEvents()
    {
        character.inputManager.inputReader.MoveEvent += OnMove;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
    }

    protected override void UnSubscribeEvents()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        if (null != character && null != character.inputManager && null != character.inputManager.inputReader)
        {
            character.inputManager.inputReader.MoveEvent -= OnMove;
        }
    }

    // 새 숲이 만들어지므로 걸어서 갈 수 있는 땅을 다시 계산하게 한다.
    private void OnSceneLoaded(UnityEngine.SceneManagement.Scene _scene, UnityEngine.SceneManagement.LoadSceneMode _mode)
    {
        landing.Invalidate();
    }

    private void OnMove(Vector2 _input)
    {
        if (false == bActivated) return;

        ctx.moveInput = _input;
    }
}
