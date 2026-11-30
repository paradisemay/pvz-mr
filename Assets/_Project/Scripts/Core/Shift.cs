using System;
using System.Collections.Generic;

namespace Pvz.Core
{
    /// <summary>
    /// One work shift: the warehouse, the counter, order generation, the scheduled supply delivery and statistics.
    /// The shift is over when the delivery has arrived and every box has been received and handed over.
    /// </summary>
    public sealed class Shift : IDisposable
    {
        private readonly Dictionary<BoxId, BoxRecord> _pendingIntake = new Dictionary<BoxId, BoxRecord>();
        private readonly HashSet<string> _orderNumbers = new HashSet<string>();
        private readonly SupplyPlan _supplyPlan;
        private OrderGenerator _generator;

        public Shift(BoxCatalog catalog, IRandomSource random, ScoringRules rules = null, SupplyPlan supplyPlan = null,
            int bagChancePercent = 0)
        {
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            Desk = new PickupDesk(catalog);
            Stats = new ShiftStats(Desk, rules);
            BoxReceived += Stats.OnBoxReceived;
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _generator = new OrderGenerator(_random, bagChancePercent);
            _supplyPlan = supplyPlan ?? SupplyPlan.None;
            foreach (var box in catalog.Boxes) _orderNumbers.Add(box.OrderNumber);
            HasScheduledDelivery = !_supplyPlan.IsEmpty;
            // A served order is gone; an abandoned one goes back to the pool for the next customers.
            // Subscribed before anyone else: the order book is up to date when the presenter and director react.
            Desk.OrderOpened += OnOrderOpened;
            Desk.ReturnOpened += OnReturnOpened;
            Desk.OrderCompleted += OnOrderCompleted;
            Desk.OrderAbandoned += OnOrderAbandoned;
            Desk.OrderLost += OnOrderLost;
            Desk.ReturnAccepted += OnReturnAccepted;
        }

        private readonly List<BoxRecord> _returnable = new List<BoxRecord>();
        private readonly HashSet<BoxId> _soldIds = new HashSet<BoxId>();
        private IRandomSource _random;

        private void OnOrderCompleted(OrderResult result)
        {
            // Handed-over boxes may come back later in the shift as returns.
            foreach (var box in result.Order.Boxes)
            {
                _returnable.Add(new BoxRecord(box, result.Order.Number));
                _soldIds.Add(box);
            }
            // The line is the book's open visits: serving the visit takes the customer out of the line.
            var visit = Book.OpenPickup(result.Order);
            if (visit != null) Book.Serve(visit);

            // T045: sometimes the customer checks a box and refuses it — it stays at the counter, to the returns bin.
            if (RefusalChancePercent > 0 && result.Order.Boxes.Count > 0 && _random.Range(0, 100) < RefusalChancePercent)
            {
                var refused = result.Order.Boxes[_random.Range(0, result.Order.Boxes.Count)];
                _returnable.RemoveAll(b => b.Id == refused); // it is not with the customer: they cannot bring it back
                Returns.Expect(refused, result.Order.Number, ReturnKind.Refusal);
                _refusedOrders.Add(result.Order.Number);
                Stats.OnRefusal();
                BoxRefused?.Invoke(new BoxRecord(refused, result.Order.Number));
            }
        }

        private readonly HashSet<string> _refusedOrders = new HashSet<string>();

        /// <summary>T045 (#85): returns and refusals waiting for the returns bin and the hand-in.</summary>
        public ReturnsShelf Returns { get; } = new ReturnsShelf();

        /// <summary>T045: chance that a customer refuses one box of a handed-over order.</summary>
        public int RefusalChancePercent { get; set; }

        /// <summary>T045: a customer refused a box at the counter (raised after the order counts as completed).</summary>
        public event Action<BoxRecord> BoxRefused;

        public bool WasRefused(string orderNumber) => _refusedOrders.Contains(orderNumber);

        /// <summary>T045: «Сдать возвраты» — the boxes in the returns bin are handed in (points); returns them.</summary>
        public List<BoxId> HandInReturns()
        {
            var handed = Returns.TakeBin();
            Stats.OnReturnsHandedIn(handed.Count);
            return handed;
        }

        /// <summary>
        /// T045: the end of the shift — what is in the returns bin is handed in, the rest is lost (a penalty).
        /// Returns (handed in, lost).
        /// </summary>
        public (List<BoxId> handed, List<BoxId> lost) CloseReturns()
        {
            var handed = HandInReturns();
            var lost = Returns.TakeLost();
            Stats.OnReturnsLost(lost.Count);
            return (handed, lost);
        }

        // An order opened at the desk without joining the line (tests, single-customer use) is not in the book.
        private void OnOrderOpened(Order order)
        {
            var visit = Book.OpenPickup(order);
            if (visit != null) Book.Open(visit);
        }

        private void OnReturnOpened(ReturnRequest request)
        {
            var visit = OpenReturn(request);
            if (visit != null) Book.Open(visit);
        }

        private void OnOrderAbandoned(Order order)
        {
            var visit = Book.OpenPickup(order);
            if (visit != null) Book.Abandon(visit); // the order goes back to the pool for the next customers
            // T047: unless a box of it is missing — the next customer would wait for it in vain all the same.
            foreach (var box in order.Boxes)
                if (_missing.Contains(box)) { _notForSale.Add(order.Number); break; }
        }

        /// <summary>T047: every box of the order not handed over yet is missing from the warehouse.</summary>
        private bool OnlyMissingLeft(ServiceSession session)
        {
            var any = false;
            foreach (var box in session.Order.Boxes)
            {
                if (session.IsDelivered(box)) continue;
                if (!_missing.Contains(box)) return false;
                any = true;
            }
            return any;
        }

        private void OnReturnAccepted(ReturnRequest request)
        {
            var visit = OpenReturn(request);
            if (visit != null) Book.Serve(visit);
            Returns.Expect(request.Box, request.OrderNumber, ReturnKind.Return); // T045: to the returns bin, not written off
        }

        private Visit OpenReturn(ReturnRequest request)
        {
            foreach (var visit in Book.Line) if (visit.Return == request) return visit;
            return null;
        }

        /// <summary>Every customer of the shift and where their visit stands (the order list on the counter).</summary>
        public OrderBook Book { get; } = new OrderBook();

        /// <summary>A supply box was scanned and moved into the warehouse.</summary>
        public event Action<BoxRecord> BoxReceived;

        /// <summary>A supply delivery has arrived (its boxes are not in the warehouse until scanned).</summary>
        public event Action<IReadOnlyList<BoxRecord>> DeliveryExpected;

        public PickupDesk Desk { get; }
        public ShiftStats Stats { get; }

        /// <summary>Number of different orders of the shift so far (initial stock + arrived deliveries).</summary>
        public int OrdersTotal => _orderNumbers.Count;

        public bool HasOrdersLeft
        {
            get
            {
                foreach (var box in Desk.Catalog.Boxes) if (!_notForSale.Contains(box.OrderNumber)) return true;
                return false;
            }
        }

        private readonly HashSet<string> _notForSale = new HashSet<string>();

        /// <summary>
        /// T036 (#80): orders lying in the warehouse that nobody picks up this shift (spare boxes in the pile from the
        /// hatch — other days' orders). They are scanned as «another order», never come to the counter and do not count
        /// towards the shift. Set before customers come.
        /// </summary>
        private readonly HashSet<BoxId> _missing = new HashSet<BoxId>();

        /// <summary>
        /// T047 (#86): boxes that are in the orders but not in the warehouse (never delivered, lost). Set before customers
        /// come; the boxes are not dropped out of the hatch.
        /// </summary>
        public void MarkMissing(IEnumerable<BoxId> boxes)
        {
            if (boxes == null) throw new ArgumentNullException(nameof(boxes));
            foreach (var box in boxes) _missing.Add(box);
        }

        public bool IsMissing(BoxId box) => _missing.Contains(box);

        public int MissingCount => _missing.Count;

        /// <summary>T047: an order was reported lost («Не найден», and rightly so).</summary>
        public event Action<Order> OrderLost;

        /// <summary>T047: «Не найден» was pressed, but every box of the order is in the warehouse.</summary>
        public event Action<Order> FalseNotFound;

        /// <summary>
        /// T047 (#86): the player reports that a box of the order at the counter is not in the warehouse. True and the
        /// order is closed as lost (the customer leaves calmly, a few points for honesty, its other boxes stay unsold);
        /// false and it is a penalty — the box is there, the customer keeps waiting.
        /// </summary>
        public bool DeclareNotFound()
        {
            if (!Desk.HasActiveOrder) return false;
            var session = Desk.ActiveSession;
            var missing = false;
            foreach (var box in session.Order.Boxes)
                if (!session.IsDelivered(box) && _missing.Contains(box)) { missing = true; break; }
            if (!missing)
            {
                Stats.OnFalseNotFound();
                FalseNotFound?.Invoke(session.Order);
                return false;
            }
            Desk.CloseAsLost();
            return true;
        }

        private void OnOrderLost(Order order)
        {
            var visit = Book.OpenPickup(order);
            if (visit != null) Book.MarkLost(visit);
            _notForSale.Add(order.Number); // its boxes still in the warehouse are not sold to anyone else
            Stats.OnLostOrder();
            OrderLost?.Invoke(order);
        }

        public void MarkNotForSale(IEnumerable<string> orderNumbers)
        {
            if (orderNumbers == null) throw new ArgumentNullException(nameof(orderNumbers));
            foreach (var number in orderNumbers)
            {
                if (string.IsNullOrEmpty(number)) continue;
                _notForSale.Add(number);
                _orderNumbers.Remove(number);
            }
        }

        public bool IsForSale(string orderNumber) => !_notForSale.Contains(orderNumber);

        public bool HasPendingIntake => _pendingIntake.Count > 0;

        public int PendingIntakeCount => _pendingIntake.Count;

        /// <summary>Size of the last delivery and how many of its boxes were already received.</summary>
        public int DeliverySize { get; private set; }
        public int DeliveryReceived => DeliverySize - _pendingIntake.Count;

        /// <summary>The planned delivery has not arrived yet.</summary>
        public bool HasScheduledDelivery { get; private set; }

        /// <summary>
        /// The planned delivery should arrive now: enough customers were served, or there is nothing left to sell.
        /// Never due while a customer is being served.
        /// </summary>
        public bool IsDeliveryDue => HasScheduledDelivery && !IsTimeUp && !Desk.HasCustomer &&
                                     (Stats.OrdersCompleted >= _supplyPlan.AfterOrders || !HasOrdersLeft);

        public bool IsPendingIntake(BoxId id) => _pendingIntake.ContainsKey(id);

        /// <summary>
        /// Everything is sold and received — or the shift time ran out and the last customer at the counter is done
        /// (orders left in the warehouse simply stay unserved).
        /// </summary>
        public bool IsOver => IsTimeUp
            ? !Desk.HasCustomer
            : !HasOrdersLeft && !Desk.HasCustomer && !HasPendingIntake && !HasScheduledDelivery && Book.Line.Count == 0;

        /// <summary>The shift clock (time only; the consequences of running out are handled here, in <see cref="Tick"/>).</summary>
        public ShiftClock Clock { get; } = new ShiftClock();

        /// <summary>Length of the shift, seconds; 0 = no time limit (the shift lasts until everything is sold).</summary>
        public double TimeLimitSeconds
        {
            get => Clock.LimitSeconds;
            set => Clock.LimitSeconds = value;
        }

        public double? StartedAt => Clock.StartedAt;

        /// <summary>The shift time ran out: nobody new joins the line and no delivery comes any more.</summary>
        public bool IsTimeUp => Clock.HasRunOut;

        /// <summary>
        /// The shift time ran out (raised once). The argument lists the customers who were still waiting in line and
        /// went home; the one already at the counter is served to the end.
        /// </summary>
        public event Action<IReadOnlyList<Visit>> TimeUp;

        /// <summary>Starts the shift clock (only the first call counts).</summary>
        public void Start(double now) => Clock.Start(now);

        /// <summary>Seconds of the shift left, or null when there is no time limit or the clock has not started.</summary>
        public double? TimeLeft(double now) => Clock.LimitSeconds > 0 ? Clock.TimeLeft(now) : null; // a shift without a limit shows no clock, even when ended early

        /// <summary>The customer shows a barcode on their phone, scanned before anything is served (T035).</summary>
        public bool RequiresCustomerCode
        {
            get => Desk.RequiresCustomerCode;
            set => Desk.RequiresCustomerCode = value;
        }

        /// <summary>The player scanned the barcode the customer at the counter shows.</summary>
        public bool ScanCustomerCode() => Desk.ScanCustomerCode();

        /// <summary>
        /// The player ends the shift early (T033, «Завершить смену» on the counter computer): it goes as when the time runs
        /// out — the line goes home, the customer at the counter is served to the end, no delivery comes any more.
        /// </summary>
        public void EndNow(double now)
        {
            Clock.EndNow();
            CheckTime(now);
        }

        /// <summary>The time ran out: the line goes home (the customer at the counter stays), then <see cref="TimeUp"/>.</summary>
        private void CheckTime(double now)
        {
            // A shift that already ended (everything sold) stops the clock: the time can no longer run out.
            if (!IsTimeUp && IsOver) return;
            if (!Clock.TryRunOut(now)) return;
            var sentAway = new List<Visit>();
            foreach (var visit in Book.Line)
            {
                if (!IsAtCounter(visit)) sentAway.Add(visit);
            }
            Book.Leave(sentAway); // out of the line, with one Changed for all of them
            TimeUp?.Invoke(sentAway); // the line and IsTimeUp are already committed
        }

        private bool IsAtCounter(Visit visit) => visit.Kind == VisitKind.Pickup
            ? Desk.HasActiveOrder && Desk.ActiveOrder == visit.Order
            : Desk.ActiveReturn == visit.Return;

        /// <summary>Replaces the randomness (e.g. a fixed seed in tests). Affects orders created afterwards.</summary>
        public void UseRandomSource(IRandomSource random)
        {
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _generator = new OrderGenerator(_random, BagChancePercent) {
                UrgentChancePercent = UrgentChancePercent,
            };
        }

        /// <summary>Share of the patience after which the customer starts hurrying the player.</summary>
        public const double HurryFraction = 0.6;

        /// <summary>The customer told the player to hurry up (once per customer).</summary>
        public event Action<Order> CustomerHurried;

        /// <summary>The customer ran out of patience and left; the order's boxes stay in the warehouse.</summary>
        public event Action<Order> OrderAbandoned
        {
            add => Desk.OrderAbandoned += value;
            remove => Desk.OrderAbandoned -= value;
        }

        /// <summary>How long a customer waits at the counter, seconds; 0 = forever.</summary>
        public double PatienceSeconds { get; set; }

        private double _urgentPatienceFactor = 0.6;

        /// <summary>Share (0..1] of the usual patience an urgent customer has.</summary>
        public double UrgentPatienceFactor
        {
            get => _urgentPatienceFactor;
            set
            {
                // 0 would mean "waits forever" — the opposite of urgent.
                if (value <= 0 || value > 1) throw new ArgumentOutOfRangeException(nameof(value), value, "Expected a share in (0, 1].");
                _urgentPatienceFactor = value;
            }
        }

        /// <summary>How long the customer with <paramref name="order"/> waits at the counter, seconds; 0 = forever.</summary>
        public double PatienceFor(Order order) =>
            order != null && order.IsUrgent ? PatienceSeconds * UrgentPatienceFactor : PatienceSeconds;

        /// <summary>
        /// Advances customer patience. Call regularly with the current time.
        /// A customer who has already received part of the order waits until it is complete: leaving with some boxes
        /// would take them out of stock and leave an incomplete order behind.
        /// </summary>
        public void Tick(double now)
        {
            CheckTime(now);
            if (!Desk.HasActiveOrder) return;
            var session = Desk.ActiveSession;
            // T047: what is left of the order is nowhere in the warehouse — nothing can complete it but «Не найден».
            var onlyMissingLeft = OnlyMissingLeft(session);
            if (onlyMissingLeft && IsTimeUp)
            {
                // The shift is over and nobody said «Не найден»: the customer gives up (the shift must be able to end).
                Desk.Abandon();
                return;
            }
            var patience = PatienceFor(session.Order);
            // A customer who already got part of the order waits for the rest — unless the rest does not exist.
            if (patience <= 0 || (session.DeliveredCount > 0 && !onlyMissingLeft)) return;
            var waited = now - session.OpenedAt;
            if (!session.Hurried && waited >= patience * HurryFraction)
            {
                session.MarkHurried();
                CustomerHurried?.Invoke(session.Order);
            }
            if (waited >= patience) Desk.Abandon();
        }

        /// <summary>
        /// Share of patience the customer at the counter has left (1 = just arrived, 0 = leaving), or null when
        /// patience is not ticking: no customer, infinite patience, or the order is already being handed over.
        /// </summary>
        public double? PatienceRemaining(double now)
        {
            if (!Desk.HasActiveOrder) return null;
            var session = Desk.ActiveSession;
            var patience = PatienceFor(session.Order);
            if (patience <= 0 || session.DeliveredCount > 0) return null;
            var left = 1.0 - (now - session.OpenedAt) / patience;
            return Math.Max(0.0, Math.Min(1.0, left));
        }

        /// <summary>Probability (0..100) that a customer also asks for a bag.</summary>
        public int BagChancePercent
        {
            get => _generator.BagChancePercent;
            set => _generator.BagChancePercent = value;
        }

        /// <summary>Probability (0..100) that a customer is in a hurry (less patience, bonus points).</summary>
        public int UrgentChancePercent
        {
            get => _generator.UrgentChancePercent;
            set => _generator.UrgentChancePercent = value;
        }

        /// <summary>How many customers may wait in line (including the one at the counter).</summary>
        public int QueueLength { get; set; } = 1;

        /// <summary>Most customers that stood in line at the same time during the shift.</summary>
        public int MaxQueueLength { get; private set; }

        /// <summary>Chance (0..100) that a new customer in line comes to return a box instead of picking up an order.</summary>
        public int ReturnChancePercent { get; set; }

        /// <summary>Why each customer in line came, oldest first; the first one is served next.</summary>
        public IReadOnlyList<Visit> QueuedVisits => Book.Line;

        /// <summary>Orders of the pickup customers in line, oldest first.</summary>
        public IReadOnlyList<Order> QueuedOrders
        {
            get
            {
                var orders = new List<Order>();
                foreach (var visit in Book.Line) if (visit.Kind == VisitKind.Pickup) orders.Add(visit.Order);
                return orders;
            }
        }

        public bool CanEnqueue => !IsTimeUp && Book.Line.Count < Math.Max(1, QueueLength) && HasUnreservedOrders;

        /// <summary>T044 (#84): somebody would come now, but the line is full.</summary>
        public bool IsLineFull => !IsTimeUp && Book.Line.Count >= Math.Max(1, QueueLength) && HasUnreservedOrders;

        /// <summary>
        /// T044 (#84): a customer came while the line was full and left at once. Their order stays in the warehouse
        /// for a later customer; the summary says how many did not stay.
        /// </summary>
        public void TurnAway() => Stats.OnTurnedAway();

        /// <summary>
        /// A new customer joins the line. Usually they come for an order nobody in line has yet (it is reserved,
        /// so two customers never share an order); with <see cref="ReturnChancePercent"/> they bring back a box from
        /// an order handed over earlier. Returns only happen while there are still orders to sell, so they never
        /// stretch the end of the shift. False when the line is full or nothing is left.
        /// </summary>
        public bool TryEnqueue(out Visit visit)
        {
            visit = null;
            if (!CanEnqueue) return false;
            if (ReturnChancePercent > 0 && _returnable.Count > 0 && _random.Range(0, 100) < ReturnChancePercent)
            {
                var index = _random.Range(0, _returnable.Count);
                var box = _returnable[index];
                _returnable.RemoveAt(index);
                visit = Visit.ForReturn(new ReturnRequest(box.Id, box.OrderNumber));
                Join(visit);
                return true;
            }
            visit = JoinPickup();
            return visit != null;
        }

        /// <summary>
        /// Reserves an order for a new pickup customer regardless of <see cref="QueueLength"/> (tests and single-customer use).
        /// Returns null when every order in the warehouse is already taken by someone.
        /// </summary>
        public Order NextOrder() => JoinPickup()?.Order;

        /// <summary>A new pickup customer joins the line; returns their visit (null when nothing is left to promise).</summary>
        private Visit JoinPickup()
        {
            var order = _generator.CreateRandomOrder(Desk.Catalog, ReservedNumbers());
            if (order == null) return null;
            var visit = Visit.Pickup(order);
            Join(visit);
            return visit;
        }

        private void Join(Visit visit)
        {
            // Everything about the shift is up to date before the book tells its listeners.
            MaxQueueLength = Math.Max(MaxQueueLength, Book.Line.Count + 1);
            Book.Join(visit);
        }

        /// <summary>The first customer in line reached the counter: their order (or return) is opened.</summary>
        public Visit OpenNext(double now)
        {
            if (Book.Line.Count == 0) throw new InvalidOperationException("Nobody is waiting in line.");
            var visit = Book.Line[0];
            switch (visit.Kind)
            {
                case VisitKind.Return: Desk.OpenReturn(visit.Return); break;
                default: Desk.OpenOrder(visit.Order, now); break;
            }
            return visit; // the book marks the visit «at the counter» from the desk's Opened events
        }

        /// <summary>Some order in the warehouse is not promised to any customer yet.</summary>
        public bool HasUnreservedOrders
        {
            get
            {
                var reserved = ReservedNumbers();
                foreach (var box in Desk.Catalog.Boxes)
                {
                    if (!reserved.Contains(box.OrderNumber)) return true;
                }
                return false;
            }
        }

        public bool IsReserved(string orderNumber)
        {
            foreach (var visit in Book.Line) if (visit.ReservedOrderNumber == orderNumber) return true;
            return false;
        }

        /// <summary>A customer left the line before reaching the counter; their order (or return) is dropped.</summary>
        public void LeaveQueue(Visit visit)
        {
            if (visit == null) return;
            if (IsAtCounter(visit)) return;
            var entry = Book.Find(visit);
            if (entry != null && entry.State == VisitState.Waiting) Book.Leave(new[] { visit });
        }

        /// <summary>Removes a visitor struck in the secret mode and frees the counter or queue slot.</summary>
        public bool RemoveVisitor(Visit visit)
        {
            if (visit == null || Book.Find(visit)?.IsOpen != true) return false;
            if (!IsAtCounter(visit))
            {
                LeaveQueue(visit);
                return true;
            }
            if (visit.Kind == VisitKind.Pickup) Desk.Abandon();
            else
            {
                Desk.AbandonReturn();
                Book.Abandon(visit);
            }
            return true;
        }

        /// <summary>Same as <see cref="LeaveQueue(Visit)"/> for a pickup customer.</summary>
        public void LeaveQueue(Order order)
        {
            var visit = Book.OpenPickup(order);
            if (visit != null) LeaveQueue(visit);
        }

        private HashSet<string> ReservedNumbers()
        {
            // Orders not for sale this shift are as good as taken: nobody comes for them (T036).
            var numbers = new HashSet<string>(_notForSale);
            // An order opened at the desk without joining the line (tests, single-customer use) is taken too.
            if (Desk.HasActiveOrder) numbers.Add(Desk.ActiveOrder.Number);
            foreach (var visit in Book.Line)
            {
                if (visit.ReservedOrderNumber != null) numbers.Add(visit.ReservedOrderNumber);
            }
            // #106: an order whose boxes are still being received from the delivery is not ready — a customer for it
            // would get the boxes received so far, and the rest would be sold again under the same number.
            foreach (var pending in _pendingIntake.Values) numbers.Add(pending.OrderNumber);
            return numbers;
        }

        /// <summary>If the planned delivery is due, makes it arrive and returns its boxes (to be spawned in the room).</summary>
        public bool TryTakeDueDelivery(out IReadOnlyList<BoxRecord> boxes)
        {
            if (!IsDeliveryDue)
            {
                boxes = Array.Empty<BoxRecord>();
                return false;
            }
            HasScheduledDelivery = false;
            boxes = _supplyPlan.Boxes;
            ExpectDelivery(boxes);
            return true;
        }

        /// <summary>Announces an (unplanned) supply delivery. The boxes must be scanned to enter the warehouse.</summary>
        public void ExpectDelivery(IEnumerable<BoxRecord> boxes)
        {
            if (boxes == null) throw new ArgumentNullException(nameof(boxes));
            var delivery = new List<BoxRecord>(boxes);
            // Validate the whole batch before changing anything, so a bad delivery never half-applies.
            var ids = new HashSet<BoxId>();
            foreach (var box in delivery)
            {
                if (box == null) throw new ArgumentException("Delivery contains a null box.", nameof(boxes));
                if (!ids.Add(box.Id) || Desk.Catalog.Contains(box.Id) || _pendingIntake.ContainsKey(box.Id) || _soldIds.Contains(box.Id))
                    throw new ArgumentException($"Box {box.Id} is duplicated, already in the warehouse or on its way.", nameof(boxes));
                // A delivery brings new orders only; topping up an existing order would let it be issued incomplete.
                if (_orderNumbers.Contains(box.OrderNumber))
                    throw new ArgumentException($"Order {box.OrderNumber} already exists in this shift.", nameof(boxes));
            }
            foreach (var box in delivery)
            {
                _pendingIntake.Add(box.Id, box);
                _orderNumbers.Add(box.OrderNumber);
            }
            DeliverySize = _pendingIntake.Count;
            DeliveryExpected?.Invoke(delivery);
        }

        /// <summary>
        /// Scanner input: accepts a delivered box into the warehouse on its first scan,
        /// otherwise asks the counter how the box relates to the current customer.
        /// </summary>
        public ScanOutcome Scan(BoxId id)
        {
            // The box a returning customer brought wins over everything else.
            if (Desk.HasActiveReturn && Desk.ActiveReturn.Box == id) return Desk.Scan(id);
            if (!_pendingIntake.TryGetValue(id, out var record)) return Desk.Scan(id);

            _pendingIntake.Remove(id);
            Desk.Catalog.Add(record);
            BoxReceived?.Invoke(record);
            return new ScanOutcome(ScanStatus.Received, id, record.OrderNumber);
        }

        /// <summary>
        /// Hands over boxes that were already waiting in the handover zone when the customer arrived.
        /// Only boxes the customer actually needs are offered, so waiting boxes never count as mistakes.
        /// </summary>
        public IReadOnlyList<HandoverOutcome> HandOverWaiting(IEnumerable<BoxId> boxesInZone, double now)
        {
            if (boxesInZone == null) throw new ArgumentNullException(nameof(boxesInZone));
            var outcomes = new List<HandoverOutcome>();
            foreach (var box in boxesInZone)
            {
                if (!Desk.HasActiveOrder) break;
                if (Desk.ActiveSession.Requires(box)) outcomes.Add(Desk.Handover(box, now));
            }
            return outcomes;
        }

        public void Dispose()
        {
            BoxReceived -= Stats.OnBoxReceived;
            Desk.OrderCompleted -= OnOrderCompleted;
            Desk.OrderAbandoned -= OnOrderAbandoned;
            Desk.OrderLost -= OnOrderLost;
            Desk.OrderOpened -= OnOrderOpened;
            Desk.ReturnOpened -= OnReturnOpened;
            Desk.ReturnAccepted -= OnReturnAccepted;
            Stats.Dispose();
        }
    }
}
