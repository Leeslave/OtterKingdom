// 작업장 머지를 광장 위에 겹쳐 열 때(복사본 광장 실험) 작업장이 GameManager의 저장 객체를 같이 쓰도록 하는 창.
// 작업장 상태를 이 객체 안에 두면 GameManager가 저장할 때(30초마다 · 장소 이동 · 일시정지) 작업장도 함께 저장된다.
public partial class GameManager
{
    /// <summary>지금 들고 있는 저장 안의 작업장 칸 (없으면 null)</summary>
    public MergeWorkshopState MergeWorkshopState
    {
        get => save?.mergeWorkshop;
        set { if (save != null) save.mergeWorkshop = value; }
    }

    /// <summary>작업장 납품 · 닫기 때 바로 저장 (가방 · 골드 · 정착과 한 번에)</summary>
    public void SaveForMergeWorkshop() => SaveNow();
}
