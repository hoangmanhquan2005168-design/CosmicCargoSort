using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using CosmicCargo.Player;
using CosmicCargo.Motion;
using UnityEngine.UI;

// Sole owner of level outcome, sequential Orders and six-slot completed-product Storage.
[DefaultExecutionOrder(50)]
public partial class GameManager : MonoBehaviour
{
    // Base Storage size comes from ShelfLimits (single source). Extra Slot adds one more slot at runtime.
    public const int StorageCapacity = ShelfLimits.BaseStorageCapacity;

    [Header("Existing ending panels")]
    [SerializeField] private GameObject winPanel;
    [SerializeField] private GameObject losePanel;
    [SerializeField] private Button claimWinBonusButton;
    [SerializeField] private Button completeWinButton;
    [SerializeField] private WinRewardReel winReward;
    [SerializeField] private CosmicCargo.Popups.LevelChestProgressView winChestProgress;
    [SerializeField] private TMP_Text completedCoinAmount;
    [SerializeField] private TMP_Text winLevelLabel;
    [SerializeField] private TMP_Text failLevelLabel;
    private Coroutine winBonusRoutine;
    private int rolledWinMultiplier;
    [Header("Timer")]
    public float levelTime=300f;
    [SerializeField] private TMP_Text timerText;
    [Header("Board")]
    [SerializeField] private BoardManager boardManager;
    [Header("Revive (optional)")]
    [SerializeField] private CosmicCargo.Revive.ReviveController revive;
    [Header("Victory sequence (optional, chỉ trình bày trước màn Win)")]
    [SerializeField] private CosmicCargo.Motion.VictorySequence victorySequence;
    private float currentTime;
    private bool isGameOver,isPaused,restarting,won;
    private bool reviveHold; // popup Hồi sinh đang mở: đồng hồ dừng, chặn thao tác (chưa vào EndRun)
    private float victoryRemainingTime;
    public float VictoryRemainingTime => victoryRemainingTime;
    private bool FinishedInTime => levelTime > 0f && currentTime > 0f;
    // Game không còn sao; save vẫn giữ trường bestStars (hợp lệ 1..3) nên mọi trận thắng ghi mức cao nhất.
    private const int SavedWinStars = 3;
    private readonly List<CargoOrder> sequence=new List<CargoOrder>();
    private readonly StoredCargo[] storage = new StoredCargo[StorageCapacity + 1];
    public int ActiveStorageCapacity { get; private set; } = StorageCapacity;
    private ItemDrag activeDrag;
    private CargoRequirement[] remaining=new CargoRequirement[0];
    private int orderIndex;
    private long nextToken;
    private long nextReceipt;
    public string PresentationSession { get; private set; }
    internal bool IsPlacementSettling { get; set; }
    public bool IsPresentationLocked => IsPlacementSettling || Motion && Motion.HasPendingCargo;
    public bool CanPauseRun => !restarting && (!isGameOver || won && IsPresentationLocked);
    public bool PresentationPaused => isPaused || tutorialModal;
    public bool IsGameOver => isGameOver;
    public bool IsPaused => isPaused;
    public bool HasWon => isGameOver&&won;
    internal LevelData CurrentLevel => boardManager ? boardManager.CurrentLevel : null;
    public bool CanInteract => isActiveAndEnabled&&!isGameOver&&!isPaused&&!restarting&&!applyingBooster&&!tutorialModal&&!reviveHold;
    public int ActiveOrderIndex => orderIndex;
    public int OrderCount => sequence.Count;
    public bool AllOrdersComplete => sequence.Count>0&&orderIndex>=sequence.Count;
    public int CompletedCount { get; private set; }
    public int DeliveredCount { get; private set; }
    public int OverflowCount { get; private set; }
    public int StorageCount { get {int n=0;foreach(var x in storage)if(x!=null)n++;return n;} }
    public StoredCargo GetStored(int slot) => slot>=0&&slot<ActiveStorageCapacity?storage[slot]:null;
    public CargoRequirement[] GetOrderSnapshot()
    {
        var copy=new CargoRequirement[remaining.Length];for(int i=0;i<copy.Length;i++)copy[i]=new CargoRequirement(remaining[i].type,remaining[i].quantity);return copy;
    }
    public int Remaining(ItemType type) {foreach(var x in remaining)if(x.type==type)return x.quantity;return 0;}
    internal bool TryClaimDrag(ItemDrag drag)
    {
        // A pointer can be released outside the player window without a
        // matching mouse-up callback. Reclaim ownership when that stale
        // gesture is no longer actually held.
        if (activeDrag && !activeDrag.IsDragging) activeDrag = null;
        if (!CanInteract || IsPresentationLocked || !drag || activeDrag || (shuffleTask != null && !shufflePreview)) return false;
        activeDrag = drag;
        // Người chơi bắt đầu hành động: thời gian tính lại dù thẻ tutorial còn hiện.
        tutorialTimerHold = false;
        InvalidateShuffleLesson();
        return true;
    }

    internal bool OwnsDrag(ItemDrag drag) => CanInteract && activeDrag == drag && drag && drag.IsDragging;

    internal void ReleaseDrag(ItemDrag drag)
    {
        if (activeDrag == drag) activeDrag = null;
    }

    private void CancelDrag()
    {
        var drag = activeDrag;
        activeDrag = null;
        if (drag) drag.CancelActiveDrag();
    }

    private CosmicCargo.Motion.SceneMotionDirector Motion => CosmicCargo.Motion.MotionRuntime.Director;
    private void Start()
    {
        if (boardManager && boardManager.LevelEntryBlocked) { enabled = false; return; }
        if (winPanel)
        {
            var canvas = winPanel.GetComponentInParent<Canvas>(true);
            BoosterHud.Attach(this, canvas);
            if (PlayerSession.TutorialsEnabled) tutorial = TutorialCoordinator.Attach(this, canvas);
        }
        var source=boardManager?boardManager.CurrentLevel:null;
        if (source && source.timerSeconds > 0 && !float.IsInfinity(source.timerSeconds))
            levelTime = source.timerSeconds;
        InitializeRun(source!=null&&source.orders.Count>0?source.orders:DeriveOrders(source));
    }

    private static List<CargoOrder> DeriveOrders(LevelData data)
    {
        var counts=new int[ItemTypeCatalog.Count];if(data!=null)foreach(var row in data.shelfData.rows)foreach(var cell in row.cells)if(!cell.inactive)for(int lane=0;lane<3;lane++)foreach(var type in cell.GetStack(lane).items)if(ItemTypeCatalog.IsValid(type))counts[(int)type]++;
        var list=new List<CargoOrder>();CargoOrder order=null;
        for(int i=0;i<counts.Length;i++)if(counts[i]>0){if(counts[i]%3!=0)Debug.LogWarning("Level product count is not divisible by three: "+(ItemType)i);if(counts[i]/3==0)continue;if(order==null||order.requirements.Count==2){order=new CargoOrder();list.Add(order);}order.requirements.Add(new CargoRequirement((ItemType)i,counts[i]/3));}
        return list;
    }
    public void InitializeRun(IList<CargoOrder> orders)
    {
        var normalized = NormalizeOrders(orders);
        CancelDrag();
        ResetBoosters();
        ResetOrderCombo();
        ResetTutorialState();
        CancelWinBonus();
        rolledWinMultiplier = 0;
        SetWinBonusDisplay(false, 0);
        PresentationSession=System.Guid.NewGuid().ToString("N");nextReceipt=0;
        reviveHold=false;if(revive)revive.ResetLevel();
        if(victorySequence)victorySequence.Cancel();
        isGameOver=isPaused=restarting=won=false;victoryRemainingTime=0;Time.timeScale=1;currentTime=levelTime;orderIndex=0;nextToken=0;CompletedCount=DeliveredCount=OverflowCount=0;System.Array.Clear(storage,0,storage.Length);sequence.Clear();
        sequence.AddRange(normalized);
        remaining = System.Array.Empty<CargoRequirement>();
        if(winPanel)winPanel.SetActive(false);if(losePanel)losePanel.SetActive(false);LoadOrder();if(Motion)Motion.ResetCargoPresentation(this);UpdateTimerUI();
        if(sequence.Count==0)Debug.LogError("Level has no valid Order demand; completion is disabled until data is authored.");
        if (tutorial) tutorial.ResetRun();
        CosmicCargo.Audio.GameAudio.NewRun();
        Signal(TutorialSignal.Started);
    }

    private static List<CargoOrder> NormalizeOrders(IList<CargoOrder> orders)
    {
        var result = new List<CargoOrder>(orders?.Count ?? 0);
        if (orders == null) return result;
        foreach (var order in orders)
        {
            var copy = new CargoOrder();
            if (order?.requirements != null)
                foreach (var requirement in order.requirements)
                {
                    if (requirement == null || requirement.quantity < 1 || !ItemTypeCatalog.IsValid(requirement.type))
                        throw new System.ArgumentException("Invalid Order requirement.", nameof(orders));
                    var existing = copy.requirements.Find(r => r.type == requirement.type);
                    if (existing == null)
                        copy.requirements.Add(new CargoRequirement(requirement.type, requirement.quantity));
                    else
                        existing.quantity = checked(existing.quantity + requirement.quantity);
                }
            if (copy.requirements.Count < 1 || copy.requirements.Count > 2)
                throw new System.ArgumentException("Each Order must have one or two distinct product requirements.", nameof(orders));
            result.Add(copy);
        }
        return result;
    }
    private void LoadOrder()
    {
        if(orderIndex>=sequence.Count)return;var source=sequence[orderIndex].requirements;remaining=new CargoRequirement[source.Count];for(int i=0;i<remaining.Length;i++)remaining[i]=new CargoRequirement(source[i].type,source[i].quantity);
    }
    private int Need(ItemType type) {if(AllOrdersComplete)return -1;for(int i=0;i<remaining.Length;i++)if(remaining[i].type==type&&remaining[i].quantity>0)return i;return -1;}
    private bool OrderSatisfied() {if(remaining.Length==0)return false;foreach(var r in remaining)if(r.quantity>0)return false;return true;}
    public bool ResolveCompleted(Item item)
    {
        if(!CanInteract||!item||!item.TryMarkCompleted())return false;
        InvalidateShuffleLesson();
        CompletedCount++;
        Sprite sprite=null;Vector3 origin=item.transform.position;foreach(var sr in item.GetComponentsInChildren<SpriteRenderer>(true))if(sr.name!="ProductContactShadow"){sprite=sr.sprite;origin=sr.transform.position;break;}
        var route=new CargoRoute{session=PresentationSession,receipt=++nextReceipt,token=++nextToken,type=item.Type,sprite=sprite,sourceWorld=origin,orderIndex=orderIndex,beforeSnapshot=GetOrderSnapshot()};int need=Need(item.Type);
        int slot = need >= 0 ? -1 : System.Array.FindIndex(storage, 0, ActiveStorageCapacity, x => x == null);
        route.destination = CargoRules.CompletionDestination(need >= 0, slot);
        if (route.destination == CargoDestination.Overflow)
        {
            OverflowCount++;
            LoseGame();
            return true;
        }
        if (route.destination == CargoDestination.Order)
        {
            route.previousQuantity=remaining[need].quantity;
            remaining[need].quantity--;
            route.newQuantity=remaining[need].quantity;route.orderComplete=OrderSatisfied();
            DeliveredCount++;
            route.requirementIndex = need;
            Signal(TutorialSignal.DirectDelivery);
        }
        else
        {
            storage[slot] = new StoredCargo { token = route.token, type = item.Type, sprite = sprite };
            RememberStorageRecovery(route.token);
            if (slot == StorageCapacity) extraStorageUsed = true;
            route.destinationSlot = slot;
            Signal(TutorialSignal.Stored, value: StorageCount);
        }
        route.orderSnapshot = GetOrderSnapshot();
        if(Motion)Motion.PresentCargo(this,route);
        AdvanceOrdersAndConsume();if(Motion)Motion.RefreshCargoState(this);CheckWinCondition();return true;
    }
    private void AdvanceOrdersAndConsume()
    {
        // Synchronous finite transaction: ascending slot index, one quantity per consumed token.
        // Order advancement and Storage consumption never await an animation callback.
        while(!AllOrdersComplete&&!isGameOver){
            if(OrderSatisfied()){CompleteOrderCombo();orderIndex++;if(AllOrdersComplete)break;LoadOrder();}
            bool consumed=false;
            for(int slot=0;slot<ActiveStorageCapacity;slot++){var cargo=storage[slot];if(cargo==null)continue;int need=Need(cargo.type);if(need<0)continue;
                var before=GetOrderSnapshot();int previous=remaining[need].quantity;
                storage[slot]=null;remaining[need].quantity--;DeliveredCount++;consumed=true;
                Signal(TutorialSignal.StorageConsumed, value: slot);
                if(Motion)Motion.PresentCargo(this,new CargoRoute{session=PresentationSession,receipt=++nextReceipt,previousQuantity=previous,newQuantity=remaining[need].quantity,orderComplete=OrderSatisfied(),beforeSnapshot=before,token=cargo.token,type=cargo.type,sprite=cargo.sprite,sourceSlot=slot,destination=CargoDestination.Order,requirementIndex=need,orderIndex=orderIndex,orderSnapshot=GetOrderSnapshot()});
            }
            if(!OrderSatisfied()&&!consumed)break;
        }
    }
    private void Update()
    {
        // Keep the target alive until its final cargo flight has actually finished.
        if (ActiveStorageCapacity > StorageCapacity && extraStorageUsed &&
            storage[StorageCapacity] == null && (!Motion || !Motion.HasPendingCargo))
        {
            if (Motion) Motion.SetExtraStorage(false);
            ActiveStorageCapacity = StorageCapacity;
            extraStorageUsed = false;
        }
        if (!CanInteract) return;
        AdvanceOrderCombo(Time.deltaTime);
        int previousSecond = Mathf.FloorToInt(currentTime);
        currentTime = AdvanceTimer(currentTime, Time.deltaTime, TutorialTimerHeld);
        int second = Mathf.FloorToInt(currentTime);
        CosmicCargo.Audio.GameAudio.TimerChanged(previousSecond, second);
        UpdateTimerUI();
        CheckTimerLesson();
        if (currentTime <= 0) LoseGame();
        else if (!IsPresentationLocked) PollShuffle();
    }
    private void UpdateTimerUI() {if(timerText)timerText.text=string.Format("{0:00}:{1:00}",Mathf.FloorToInt(currentTime/60),Mathf.FloorToInt(currentTime%60));}
    public void CheckWinCondition() => WinGame();
    public void WinGame() {if(!CanInteract||activeDrag||!AllOrdersComplete||StorageCount!=0||!boardManager||boardManager.GetTotalItemCount()!=0)return;EndRun(true);}
    public void LoseGame()
    {
        if(isGameOver||reviveHold)return;
        offeredOverflowRecovery = OverflowCount > 0 ? OverflowRecoveryPoint() : null;
        bool eligible = currentTime <= 0 || offeredOverflowRecovery != null;
        if(revive&&revive.TryOffer(this,eligible)){reviveHold=true;CancelDrag();CancelShuffle();Time.timeScale=0;return;}
        EndRun(false);
    }
    /// <summary>Hồi sinh thành công: cộng giờ và chơi tiếp đúng trạng thái bàn chơi.</summary>
    public void ResumeFromRevive(float seconds)
    {
        if(!reviveHold||isGameOver)return;
        if (offeredOverflowRecovery != null) RestoreOverflowStorage();
        reviveHold=false;Time.timeScale=1;currentTime+=Mathf.Max(0,seconds);UpdateTimerUI();
    }
    /// <summary>Bỏ hồi sinh (X): vào màn Thất bại như cũ.</summary>
    public void DeclineRevive()
    {
        if(!reviveHold||isGameOver)return;
        offeredOverflowRecovery = null;
        reviveHold=false;EndRun(false);
    }
    private void EndRun(bool victory)
    {
        // Thắng chỉ khi xong mọi Order trước lúc hết giờ (còn đúng 0 giây là thua).
        victory = victory && FinishedInTime;
        if (victory) victoryRemainingTime = currentTime;
        isGameOver=true;won=victory;isPaused=false;Time.timeScale=1;CancelDrag();
        CancelShuffle();
        ReleaseHistory();
        Signal(victory ? TutorialSignal.Won : TutorialSignal.Failed, value: victory
            ? Mathf.RoundToInt(Mathf.Max(0, levelTime - victoryRemainingTime)) : OverflowCount > 0 ? 1 : 0);
        if (victory && boardManager && boardManager.ProgressionLevelId > 0)
        {
            if (winChestProgress) winChestProgress.Show(PlayerSession.Data);
            double elapsedMs = System.Math.Round(System.Math.Max(0d, (double)levelTime - victoryRemainingTime) * 1000);
            PlayerSession.RecordWin(boardManager.ProgressionLevelId, SavedWinStars, (int)System.Math.Min(int.MaxValue, elapsedMs));
            if (winChestProgress) winChestProgress.Show(PlayerSession.Data, true);
        }
        var levelLabel = victory ? winLevelLabel : failLevelLabel;
        if (levelLabel && boardManager && boardManager.CurrentLevel)
            CosmicCargo.Home.UiText.Write(levelLabel, $"Level {boardManager.CurrentLevel.levelNumber}");
        if (victory)
        {
            RefreshWinBonus();
        }
        if (!victory && boardManager && boardManager.ProgressionLevelId > 0)
            PlayerSession.RecordFailure(attemptId);
        if(winPanel)winPanel.SetActive(false);if(losePanel)losePanel.SetActive(false);
        // Thắng: đoạn trình diễn "CHIẾN THẮNG" (nếu có) được bật thay panel Win; xong nó tự bật panel Win.
        var winTarget=victory&&victorySequence&&winPanel?victorySequence.Arm(winPanel):winPanel;
        if(victory&&Motion)Motion.ShowCargoEnding(winTarget);
        else{if(Motion)Motion.CancelCargoAndReconcile(this);var target=victory?winTarget:losePanel;if(target)target.SetActive(true);}
    }

    private void SetWinBonusDisplay(bool canClaim, int multiplier, int bonus = 0, bool animate = false, int baseReward = 0)
    {
        if (claimWinBonusButton) claimWinBonusButton.interactable = canClaim;
        if (winReward) winReward.ResetDisplay(multiplier, bonus, animate, baseReward);
    }

    private void RefreshWinBonus(bool settled = false, bool animate = false)
    {
        int level = boardManager ? boardManager.ProgressionLevelId : 0;
        var player = PlayerSession.Data;
        if (completedCoinAmount) completedCoinAmount.text = $"+{player?.GetLevelCoinAwards(level) ?? 0:N0}";
        if (player == null || !player.TryGetWinBonus(level, out int baseCoins, out int multiplier))
        {
            bool retry = level > 0 && player != null && !player.BestFor(level).HasValue;
            SetWinBonusDisplay(retry, 0);
            return;
        }

        int bonus = animate ? baseCoins * Mathf.Max(0, multiplier - 1) : 0;
        // Màn đã có bản ghi LevelWinBonus thì hiện như đã nhận: nút khóa, vòng nhân dừng ở ô đã nhận.
        bool claimed = multiplier != 0;
        SetWinBonusDisplay(!settled && !claimed, settled || claimed ? multiplier : 0, bonus, animate, baseCoins);
        if (multiplier != 0 && !animate && winReward) winReward.ShowStatus("Reward already claimed");
    }

    public void ClaimWinBonus()
    {
        if (!HasWon || restarting || winBonusRoutine != null || UiSceneTransition.Busy || !winPanel || !winPanel.activeInHierarchy ||
            !claimWinBonusButton || !claimWinBonusButton.interactable || !boardManager) return;

        int level = boardManager.ProgressionLevelId;
        var player = PlayerSession.Data;
        if (!PlayerSession.FlushWinResult(level) || player == null || !player.TryGetWinBonus(level, out _, out int claimed))
        {
            RefreshWinBonus();
            return;
        }

        bool spin = rolledWinMultiplier == 0;
        if (spin) rolledWinMultiplier = claimed != 0 ? claimed : Random.Range(2, 6);
        claimWinBonusButton.interactable = false;
        if (completeWinButton) completeWinButton.interactable = false;
        if (winReward) winReward.FreezePointer();
        winBonusRoutine = StartCoroutine(SettleWinBonus(player, level, spin, claimed != 0));
    }

    private IEnumerator SettleWinBonus(PlayerService player, int level, bool spin, bool alreadyClaimed)
    {
        yield return null;
        if (spin && winReward) yield return winReward.Spin(rolledWinMultiplier);
        var result = alreadyClaimed ? PlayerResult.Unchanged : player.ClaimWinBonus(level, rolledWinMultiplier);
        winBonusRoutine = null;
        if (completeWinButton) completeWinButton.interactable = true;
        if (result == PlayerResult.SaveFailed)
        {
            claimWinBonusButton.interactable = true;
            if (winReward) winReward.ShowStatus("Tap to retry reward");
            yield break;
        }
        RefreshWinBonus(settled: true, animate: result == PlayerResult.Applied);
        if (result == PlayerResult.Applied)
            CosmicCargo.Audio.GameAudio.PlayRewardClaim();
    }

    private void CancelWinBonus()
    {
        if (winBonusRoutine == null) return;
        StopCoroutine(winBonusRoutine);
        winBonusRoutine = null;
        if (completeWinButton) completeWinButton.interactable = true;
    }

    public void CompleteAndContinue()
    {
        if (!HasWon || restarting || winBonusRoutine != null || UiSceneTransition.Busy || !winPanel || !winPanel.activeInHierarchy) return;
        int level = boardManager ? boardManager.ProgressionLevelId : 0;
        if (level > 0 && !PlayerSession.FlushWinResult(level))
        {
            if (winReward) winReward.ShowStatus("Save unavailable. Try again.");
            return;
        }
        int next = PlayerSession.Data?.NextPlayableLevelAfter(level) ?? 0;
        if (next > 0 && PlayerSession.SelectLevel(next)) ReloadGameplay(restart: false);
        else UiSceneTransition.Navigate("Home");
    }

    public void ContinueAfterFailure()
    {
        if (isGameOver && !won && !restarting && losePanel && losePanel.activeInHierarchy)
            UiSceneTransition.Navigate("Home");
    }
    public void TogglePause() {SetPaused(!isPaused);}
    public void SetPaused(bool paused)
    {
        if((isGameOver&&(!won||!IsPresentationLocked))||restarting)return;isPaused=paused;CancelDrag();if(paused)CancelShuffle();Time.timeScale=paused?0:1;
        CosmicCargo.Audio.GameAudio.SetPaused(paused);
        Signal(paused ? TutorialSignal.Paused : TutorialSignal.Resumed);
    }
    public void RestartLevel()
    {
        if (restarting || winBonusRoutine != null || UiSceneTransition.Busy) return;
        int level = boardManager ? boardManager.ProgressionLevelId : 0;
        if (level > 0 && !PlayerSession.SelectLevel(level))
        {
            CosmicCargo.Motion.UiSceneTransition.Navigate("Home");
            return;
        }
        ReloadGameplay();
    }

    private void ReloadGameplay(bool restart = true)
    {
        if (restart) Signal(TutorialSignal.Restarted);
        restarting = true;
        CancelDrag();
        CancelShuffle();
        ReleaseHistory();
        Time.timeScale = 1;
        if (Motion) Motion.CancelCargoAndReconcile(this);
        SceneManager.LoadScene(gameObject.scene.buildIndex);
    }
    private void OnDisable() { CancelWinBonus(); CancelDrag(); CancelShuffle(); if (Motion) Motion.CancelCargoAndReconcile(this); if (tutorial) tutorial.ResetRun(); }
    private void OnDestroy() {Time.timeScale=1;}
    public float GetCurrentTime() => currentTime;
    public float GetLevelTime() => levelTime;
}
