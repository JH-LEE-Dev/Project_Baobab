
public struct PortalActivatedSignal { }

public struct PortalDeActivatedSignal { }

public struct StartSkyProductionSignal 
{ 
    public bool isMainMenuRelated; 
    // 하늘이 덮인 뒤 도착할 맵(하늘 그림을 이 맵 것으로 넘긴다). None이면 지금 맵 그대로.
    public MapType destinationMapType;
    
    public StartSkyProductionSignal(bool _isMainMenuRelated = false, MapType _destinationMapType = MapType.None)
    {
        isMainMenuRelated = _isMainMenuRelated;
        destinationMapType = _destinationMapType;
    }
}
public struct RollbackSkyProductionSignal { }
public struct ActivateWarningUISignal
{
    // true면 마을 차량 출발 경고(운반 상자에 원목이 남아 있음) 문구로 띄운다. 기본값은 숲 귀환 경고.
    public bool bTownDeparture;

    public ActivateWarningUISignal(bool _bTownDeparture)
    {
        bTownDeparture = _bTownDeparture;
    }
}