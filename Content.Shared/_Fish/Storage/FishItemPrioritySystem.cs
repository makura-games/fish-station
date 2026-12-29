using System.Diagnostics.CodeAnalysis;
using Content.Shared.ActionBlocker;
using Content.Shared.Examine;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Popups;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Verbs;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Enumerators;
using Robust.Shared.Utility;

namespace Content.Shared._Fish.Storage;

/// <summary>
///     Звёздочка приоритета на предметах и освобождение места в хранилище для приоритетного предмета.
///     Обычный предмет не вытесняет приоритетный; приоритетный может занять место обычного.
/// </summary>
public sealed partial class FishItemPrioritySystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<FishItemPriorityComponent> _priorityQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<InventoryComponent> _inventoryQuery = default!;
    [Dependency] private EntityQuery<ContainerManagerComponent> _containerManagerQuery = default!;
    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;
    [Dependency] private EntityQuery<StorageComponent> _storageQuery = default!;

    private static readonly SpriteSpecifier StarIcon =
        new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/Spare/star.svg"));

    /// <summary>
    ///     Пользователь текущей вставки. Нужен <see cref="SharedStorageSystem.CanInsert"/>, куда user не передаётся.
    ///     Стек возвращает внешнего пользователя после вложенной вставки.
    /// </summary>
    private readonly Stack<EntityUid?> _insertUsers = new();
    private int _insertDepth;

    private readonly List<EntityUid> _evictionOrder = new();
    private readonly List<(EntityUid Item, ItemStorageLocation Location)> _evicted = new();
    private EntityUid? _evictStorage;
    private EntityUid? _evictOwner;
    private int _evictionDepth;

    public override void Initialize()
    {
        base.Initialize();

        // Широкая подписка: GetVerbs и Examined уже заняты SharedItemSystem на ItemComponent.
        SubscribeLocalEvent<GetVerbsEvent<InteractionVerb>>(OnGetVerbs);
        SubscribeLocalEvent<ExaminedEvent>(OnExamine);
        SubscribeLocalEvent<ItemComponent, EntityTerminatingEvent>(OnItemTerminating);
    }

    private void OnGetVerbs(GetVerbsEvent<InteractionVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !_itemQuery.HasComp(args.Target))
            return;

        if (!CanTogglePriority(args.User, args.Target, quiet: true))
            return;

        var user = args.User;
        var target = args.Target;
        var starred = IsPriority(user, target);
        args.Verbs.Add(new InteractionVerb
        {
            Text = Loc.GetString(starred ? "fish-item-priority-verb-unstar" : "fish-item-priority-verb-star"),
            Icon = StarIcon,
            Act = () => TryTogglePriority(user, target),
        });
    }

    private void OnExamine(ExaminedEvent args)
    {
        if (!_itemQuery.HasComp(args.Examined) || !IsPriority(args.Examiner, args.Examined))
            return;

        args.PushMarkup(Loc.GetString("fish-item-priority-examine"));
    }

    private void OnItemTerminating(Entity<ItemComponent> ent, ref EntityTerminatingEvent args)
    {
        var query = EntityQueryEnumerator<FishItemPriorityComponent>();
        while (query.MoveNext(out var uid, out var priority))
        {
            if (!priority.Items.Remove(ent))
                continue;

            Dirty(uid, priority);
        }
    }

    /// <summary>
    ///     Запоминает пользователя вставки на время <see cref="SharedStorageSystem.Insert"/>.
    /// </summary>
    public void BeginPriorityInsert(EntityUid? user)
    {
        var inherited = _insertUsers.Count > 0 ? _insertUsers.Peek() : null;
        _insertUsers.Push(user ?? inherited);
        _insertDepth++;
    }

    /// <summary>
    ///     Сбрасывает пользователя вставки после завершения текущего вызова.
    /// </summary>
    public void EndPriorityInsert()
    {
        if (_insertDepth > 0)
            _insertDepth--;

        if (_insertUsers.Count > 0)
            _insertUsers.Pop();
    }

    private EntityUid? InsertUser => _insertUsers.Count > 0 ? _insertUsers.Peek() : null;

    /// <summary>
    ///     Помечен ли предмет звёздочкой у этого персонажа.
    /// </summary>
    public bool IsPriority(EntityUid owner, EntityUid item)
    {
        return _priorityQuery.TryComp(owner, out var priority) && priority.Items.Contains(item);
    }

    /// <summary>
    ///     Есть ли у персонажа хотя бы одна звёздочка. Магнит без отметок не сканирует полный контейнер.
    /// </summary>
    public bool HasAnyPriority(EntityUid owner)
    {
        return _priorityQuery.TryComp(owner, out var priority) && priority.Items.Count > 0;
    }

    /// <summary>
    ///     Переключает звёздочку, если персонаж может управлять приоритетом этого предмета.
    /// </summary>
    public bool TryTogglePriority(EntityUid user, EntityUid item)
    {
        if (!CanTogglePriority(user, item, quiet: false))
            return false;

        var priority = EnsureComp<FishItemPriorityComponent>(user);
        var starred = !priority.Items.Contains(item);
        if (starred)
            priority.Items.Add(item);
        else
            priority.Items.Remove(item);

        Dirty(user, priority);

        var message = Loc.GetString(
            starred ? "fish-item-priority-starred" : "fish-item-priority-unstarred",
            ("item", item));
        _popup.PopupEntity(message, user, user);
        return true;
    }

    /// <summary>
    ///     Можно ли менять приоритет: предмет доступен, персонаж может взаимодействовать, чужой закрытый контейнер недоступен.
    /// </summary>
    public bool CanTogglePriority(EntityUid user, EntityUid item, bool quiet = true)
    {
        if (!Exists(user) || !Exists(item) || TerminatingOrDeleted(item))
            return false;

        if (!_itemQuery.HasComp(item))
            return false;

        if (!_actionBlocker.CanInteract(user, item))
            return false;

        if (_interaction.InRangeAndAccessible(user, item))
            return true;

        if (IsHeldBy(user, item))
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("fish-item-priority-cannot-toggle"), user, user);

        return false;
    }

    /// <summary>
    ///     Хватит ли места, если убрать обычные предметы ради приоритетного. Состояние хранилища не меняет.
    /// </summary>
    public bool CanFitAfterPriorityEviction(
        EntityUid storageUid,
        EntityUid insertEnt,
        StorageComponent storage,
        ItemComponent item)
    {
        if (!TryGetPriorityOwner(storageUid, InsertUser, out var owner))
            return false;

        if (!IsPriority(owner.Value, insertEnt))
            return false;

        if (!TryBuildEvictionPlan(storageUid, insertEnt, storage, item, owner.Value, out var plan))
            return false;

        return plan.Count > 0;
    }

    /// <summary>
    ///     Перед вставкой приоритетного предмета вынимает обычные, если иначе места нет.
    ///     Предметы остаются снятыми до <see cref="FinishPriorityInsert"/>, чтобы неудачная вставка их вернула.
    /// </summary>
    public void PreparePriorityInsert(EntityUid storageUid, EntityUid insertEnt, EntityUid? user, StorageComponent storage)
    {
        if (_evictionDepth != 0)
            return;

        if (!_itemQuery.TryComp(insertEnt, out var item))
            return;

        // InsertAt уже занял выбранные клетки, повторный поиск места иначе вытеснит лишний предмет.
        if (storage.StoredItems.ContainsKey(insertEnt))
            return;

        if (!TryGetPriorityOwner(storageUid, user ?? InsertUser, out var owner))
            return;

        if (!IsPriority(owner.Value, insertEnt))
            return;

        if (_storage.TryGetAvailableGridSpace((storageUid, storage), (insertEnt, item), out _))
            return;

        if (!TryBuildEvictionPlan(storageUid, insertEnt, storage, item, owner.Value, out var plan))
            return;

        // Глубину ставим до снятия предметов: RestoreEvicted снова входит в Insert.
        _evicted.Clear();
        _evictStorage = storageUid;
        _evictOwner = owner;
        _evictionDepth = _insertDepth == 0 ? 1 : _insertDepth;

        foreach (var candidate in plan)
        {
            if (!storage.StoredItems.TryGetValue(candidate, out var location))
                continue;

            if (!_container.CanRemove(candidate, storage.Container))
                continue;

            if (!_container.Remove(candidate, storage.Container))
                continue;

            _evicted.Add((candidate, location));

            if (_storage.TryGetAvailableGridSpace((storageUid, storage), (insertEnt, item), out _))
                break;
        }

        if (_evicted.Count == 0 || !_storage.TryGetAvailableGridSpace((storageUid, storage), (insertEnt, item), out _))
        {
            RestoreEvicted(storageUid, storage);
            ClearEviction();
        }
    }

    /// <summary>
    ///     Завершает вытеснение: при успехе кладёт обычные предметы рядом с владельцем, иначе возвращает их в хранилище.
    /// </summary>
    public void FinishPriorityInsert(bool success)
    {
        // Вложенный Insert не должен закрывать внешнее вытеснение.
        if (_evictionDepth == 0 || _insertDepth > _evictionDepth)
            return;

        if (_evictStorage is not { } storageUid || !_storageQuery.TryComp(storageUid, out var storage))
        {
            ClearEviction();
            return;
        }

        if (!success)
        {
            RestoreEvicted(storageUid, storage);
            ClearEviction();
            return;
        }

        var dropAt = _evictOwner ?? storageUid;
        foreach (var (evicted, _) in _evicted)
        {
            if (TerminatingOrDeleted(evicted))
                continue;

            _container.AttachParentToContainerOrGrid((evicted, Transform(evicted)));
            _transform.PlaceNextTo(evicted, dropAt);
        }

        ClearEviction();
    }

    /// <summary>
    ///     Владелец приоритетов для хранилища: персонаж, который носит или держит контейнер, иначе тот, кто кладёт предмет.
    /// </summary>
    public bool TryGetPriorityOwner(EntityUid storageUid, EntityUid? user, [NotNullWhen(true)] out EntityUid? owner)
    {
        var current = storageUid;
        while (_container.TryGetContainingContainer(current, out var container))
        {
            if (_inventoryQuery.HasComp(container.Owner) || _handsQuery.HasComp(container.Owner))
            {
                owner = container.Owner;
                return true;
            }

            current = container.Owner;
        }

        if (user is { } userUid && Exists(userUid))
        {
            owner = userUid;
            return true;
        }

        owner = null;
        return false;
    }

    private bool TryBuildEvictionPlan(
        EntityUid storageUid,
        EntityUid insertEnt,
        StorageComponent storage,
        ItemComponent item,
        EntityUid owner,
        out List<EntityUid> plan)
    {
        plan = _evictionOrder;
        plan.Clear();

        foreach (var contained in storage.Container.ContainedEntities)
        {
            // Сумка без своей звёздочки тоже защищена, если внутри лежит помеченный предмет.
            if (contained == insertEnt || ContainsPriority(owner, contained))
                continue;

            if (!_container.CanRemove(contained, storage.Container))
                continue;

            plan.Add(contained);
        }

        if (plan.Count == 0)
            return false;

        plan.Sort((a, b) =>
        {
            var area = GetItemArea(a).CompareTo(GetItemArea(b));
            return area != 0 ? area : GetNetEntity(a).CompareTo(GetNetEntity(b));
        });

        var simulated = new Dictionary<Vector2i, ulong>(storage.OccupiedGrid);
        foreach (var candidate in plan)
        {
            if (!storage.StoredItems.TryGetValue(candidate, out var location))
                continue;

            UnmarkOccupied(simulated, candidate, location);
            if (FitsInOccupied((storageUid, storage), (insertEnt, item), simulated))
                return true;
        }

        return false;
    }

    private bool FitsInOccupied(
        Entity<StorageComponent> storage,
        Entity<ItemComponent> item,
        Dictionary<Vector2i, ulong> occupied)
    {
        var original = storage.Comp.OccupiedGrid;
        storage.Comp.OccupiedGrid = occupied;
        try
        {
            return _storage.TryGetAvailableGridSpace((storage.Owner, storage.Comp), (item.Owner, item.Comp), out _);
        }
        finally
        {
            storage.Comp.OccupiedGrid = original;
        }
    }

    private void RestoreEvicted(EntityUid storageUid, StorageComponent storage)
    {
        var pending = _evicted.ToArray();
        _evicted.Clear();
        foreach (var (evicted, location) in pending)
        {
            if (!_storage.InsertAt((storageUid, storage), (evicted, null), location, out _))
                _storage.Insert(storageUid, evicted, out _, user: null, storage, playSound: false);
        }
    }

    private void ClearEviction()
    {
        _evicted.Clear();
        _evictStorage = null;
        _evictOwner = null;
        _evictionDepth = 0;
    }

    private void UnmarkOccupied(Dictionary<Vector2i, ulong> occupied, EntityUid item, ItemStorageLocation location)
    {
        if (!_itemQuery.TryComp(item, out var itemComp))
            return;

        var shape = _item.GetAdjustedItemShape((item, itemComp), location);
        foreach (var box in shape)
        {
            var chunks = new ChunkIndicesEnumerator(box, StorageComponent.ChunkSize);
            while (chunks.MoveNext(out var chunk))
            {
                var chunkOrigin = chunk.Value * StorageComponent.ChunkSize;
                var left = Math.Max(box.Left, chunkOrigin.X);
                var bottom = Math.Max(box.Bottom, chunkOrigin.Y);
                var right = Math.Min(box.Right, chunkOrigin.X + StorageComponent.ChunkSize - 1);
                var top = Math.Min(box.Top, chunkOrigin.Y + StorageComponent.ChunkSize - 1);
                var existing = occupied.GetValueOrDefault(chunkOrigin, ulong.MaxValue);

                for (var x = left; x <= right; x++)
                {
                    for (var y = bottom; y <= top; y++)
                    {
                        var index = new Vector2i(x, y);
                        var chunkRelative = SharedMapSystem.GetChunkRelative(index, StorageComponent.ChunkSize);
                        var flag = SharedMapSystem.ToBitmask(chunkRelative, StorageComponent.ChunkSize);
                        existing &= ~flag;
                    }
                }

                occupied[chunkOrigin] = existing;
            }
        }
    }

    private int GetItemArea(EntityUid item)
    {
        if (!_itemQuery.TryComp(item, out var itemComp))
            return int.MaxValue;

        // Box2i хранит границы включительно, площадь считает StorageHelper.GetArea.
        return _item.GetItemShape((item, itemComp)).GetArea();
    }

    /// <summary>
    ///     Звёздочка на самом предмете или на любом предмете внутри его контейнеров.
    ///     Глубина ограничена: размер предмета падает на каждом уровне вложенности.
    /// </summary>
    private bool ContainsPriority(EntityUid owner, EntityUid item, int depth = 0)
    {
        if (IsPriority(owner, item))
            return true;

        // Дальше обычная вложенность уже не доходит. Неизвестный хвост не вытесняем.
        if (depth >= 8)
            return true;

        // Не только Storage: помеченная батарея в слоте тоже должна удержать устройство в рюкзаке.
        // У обычного предмета контейнеров нет, и Resolve тогда пишет ошибку.
        if (!_containerManagerQuery.TryComp(item, out var manager))
            return false;

        foreach (var container in _container.GetAllContainers(item, manager))
        {
            foreach (var child in container.ContainedEntities)
            {
                if (ContainsPriority(owner, child, depth + 1))
                    return true;
            }
        }

        return false;
    }

    private bool IsHeldBy(EntityUid user, EntityUid item)
    {
        var current = item;
        while (_container.TryGetContainingContainer(current, out var container))
        {
            if (container.Owner == user)
                return true;

            // Закрытое или запрещённое хранилище не считается открытым для смены приоритета.
            if (_storageQuery.HasComp(container.Owner) && !CanAccessHeldStorage(container.Owner))
                return false;

            current = container.Owner;
        }

        return false;
    }

    private bool CanAccessHeldStorage(EntityUid storage)
    {
        if (_lock.IsLocked(storage))
            return false;

        var ev = new StorageInteractAttemptEvent(true);
        RaiseLocalEvent(storage, ref ev);
        return !ev.Cancelled;
    }
}
