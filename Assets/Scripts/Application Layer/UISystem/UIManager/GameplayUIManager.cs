using UnityEngine;

public class GameplayUIManager : UIManager
{
    private IInventory inventory;
    private IInventory container;
    private IInDungeonObjProvider inDungeonObjProvider;
    private ILogCutterProvider logCutterProvider;
    private ISkillSystemProvider skillSystemProvider;
    private IShopNPC shopNPC;
    private IMoneyData moneyData;
    private LocalizationManager localizationManager;
    private IMapDataProvider mapDataProvider;
    private IWeatherProvider weatherProvider;
    private ITimeDataProvider timeDataProvider;
    private IInventory offroadContainer;
    private IDungeonResultProvider dungeonResultProvider;
    public void Initialize(InputManager _inputManager, IInventory _inventory, IInDungeonObjProvider _inDungeonObjProvider, IInventory _container,
    ILogCutterProvider _logCutterProvider, ISkillSystemProvider _skillSystemProvider, IShopNPC _shopNPC, IMoneyData _moneyData, LocalizationManager _localizeManager,
    IMapDataProvider _mapDataProvider, IWeatherProvider _weatherProvider, ITimeDataProvider _timeDataProvider, IInventory _offroadContainer,
     UIDepthController _depthController, IDungeonResultProvider _dungeonResultProvider)
    {
        base.Initialize(_inputManager, _localizeManager, _depthController);

        offroadContainer = _offroadContainer;
        weatherProvider = _weatherProvider;
        timeDataProvider = _timeDataProvider;
        mapDataProvider = _mapDataProvider;
        localizationManager = _localizeManager;
        inventory = _inventory;
        inDungeonObjProvider = _inDungeonObjProvider;
        container = _container;
        logCutterProvider = _logCutterProvider;
        skillSystemProvider = _skillSystemProvider;
        shopNPC = _shopNPC;
        moneyData = _moneyData;
        dungeonResultProvider = _dungeonResultProvider;
    }

    protected override void DataInjection(UIView view)
    {
        if (view is UIView_Popup invUI)
            invUI.DependencyInjection(inventory, moneyData);

        if (view is UIView_Unit unitUI)
            unitUI.DependencyInjection(inDungeonObjProvider.trees);

        if (view is UIView_WorldPopup worldUI)
            worldUI.DependencyInjection(container, logCutterProvider, shopNPC, offroadContainer);

        if (view is UIView_Tent tentUI)
            tentUI.DependencyInjection(skillSystemProvider, moneyData);

        if (view is UIView_ScreenModal screenModalUI && inDungeonObjProvider is ILootDataProvider lootDataProvider)
        {
            screenModalUI.SetGrowthInfoSource(lootDataProvider.GetLootGrowthTier, lootDataProvider.GetNextGrowthPrestigeLevel);
            screenModalUI.SetGrowthSeenSource(lootDataProvider.GetSeenLootGrowthTier, lootDataProvider.MarkLootGrowthTierSeen);

            // 인벤토리 키 홀드(성장 증가량 미리보기). 가방 열기 이벤트는 기존 잠금이 막는다.
            if (null != viewCtx.inputManager) screenModalUI.SetGrowthPreviewSource(viewCtx.inputManager.GetInventoryKeyHeld);

            if (NewGamePlusMode.IsActive && inDungeonObjProvider is InDungeonObjectManager objectManager) screenModalUI.SetNGPlusPillar(objectManager.NGPlusVfx);
        }

        if (view is UIView_MenuPopup menuPopupUI)
            menuPopupUI.DependencyInjection(mapDataProvider, weatherProvider, timeDataProvider);

        if(view is UIView_Result resultUI)
            resultUI.DependencyInjection(offroadContainer, inventory, dungeonResultProvider);

        if (view is UIView_CursorBox cursorBoxUI)
            viewCtx.SetCursorBoxUI(cursorBoxUI);
    }
}
