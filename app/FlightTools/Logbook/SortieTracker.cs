using FlightTools.Telemetry;

namespace FlightTools.Logbook;

// Turns the raw 10 Hz telemetry into sorties and events: graded takeoffs and landings, kills and crashes.
// Kills come from the Hooks script's running totals ("kills" packets); the tracker adds the increases.
public sealed class SortieTracker
{
    public event Action<Sortie>? SortieStarted;
    public event Action<Sortie>? SortieUpdated;
    public event Action<Sortie>? SortieEnded;

    private readonly Func<DateTime> _clock;

    private Sortie? _cur;
    private double _firstT = double.NaN;
    private double _lastUpdate = -1;
    private double _lastT;                   // model time of the last telemetry packet

    // Kill totals for the current mission as last reported, so only increases are added to a sortie.
    private long _killSim = -1;
    private int _killAa, _killAg;

    // The takeoff being graded: the first 15 s after liftoff.
    private SortieEvent? _toEvent;
    private double _toT, _toSink, _toG;
    private bool _toTouched;

    private bool _groundKnown, _onGround;
    private double _baseline = 2.0;          // AGL the aircraft reports while sitting on the ground (F-16: ~1.8 m)
    private double _airSince = -1, _groundSince = -1;
    private double _crashT = -100;
    private readonly List<(double t, double agl, double vs, double g, double ias)> _hist = new();

    public SortieTracker(Func<DateTime>? clock = null) => _clock = clock ?? (() => DateTime.Now);

    public Sortie? Current => _cur;

    public void Feed(Packet p)
    {
        switch (p.K)
        {
            case "start":
                if (_cur != null) End(p.T);   // close the previous sortie before the new mission's name is applied
                SetMission(p);
                Start(p);
                break;
            case "mission": SetMission(p); break;
            case "stop": End(p.T); _mission = _map = null; break;
            case "kills": Kills(p); break;
            case "tel":
                // A slot change in multiplayer does not restart the export script, so the only sign of a new flight
                // is a different aircraft name. Close the old sortie and start a new one (same mission and pilot).
                if (_cur != null && p.Ac != null && _cur.Aircraft != null && p.Ac != _cur.Aircraft)
                {
                    var pilot = _cur.Pilot;
                    End(_lastT);
                    Start(p);
                    _cur!.Pilot ??= pilot;
                }
                if (_cur == null) Start(p);
                _lastT = p.T;
                Telemetry(p);
                break;
        }
    }

    // The mission name and map arrive on their own packets (the Hooks script finds them), before or after the sortie starts.
    private string? _mission, _map;

    private void SetMission(Packet p)
    {
        if (!string.IsNullOrWhiteSpace(p.MissionName)) _mission = p.MissionName.Trim();
        if (!string.IsNullOrWhiteSpace(p.Map)) _map = p.Map.Trim();
        if (_cur != null)
        {
            _cur.MissionName = _mission ?? _cur.MissionName;
            _cur.Map = _map ?? _cur.Map;
        }
    }

    public void Flush() { if (_cur != null) End(double.IsNaN(_firstT) ? 0 : _firstT + _cur.DurationSec); }

    private void Start(Packet p)
    {
        if (_cur != null) End(p.T);
        _cur = new Sortie
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            StartedAt = _clock(),
            Pilot = p.Pilot,
            Aircraft = p.Ac,
            MissionName = _mission,
            Map = _map,
        };
        _firstT = double.NaN;
        _lastUpdate = -1;
        _toEvent = null;
        _groundKnown = false; _onGround = false; _baseline = 2.0;
        _airSince = _groundSince = -1; _crashT = -100;
        _hist.Clear();
        SortieStarted?.Invoke(_cur);
    }

    private void End(double t)
    {
        if (_cur == null) return;
        var s = _cur;
        FinishTakeoff(s);
        _cur = null;
        if (!double.IsNaN(_firstT)) s.DurationSec = Math.Max(s.DurationSec, t - _firstT);
        s.Events.Add(new SortieEvent(t, EventKind.End, "Sortie ended"));
        SortieEnded?.Invoke(s);
    }

    private void Telemetry(Packet p)
    {
        var s = _cur!;
        if (double.IsNaN(_firstT))
        {
            _firstT = p.T;
            s.StartT = p.T;
            s.Events.Add(new SortieEvent(p.T, EventKind.Start, "Sortie started"));
        }
        s.Aircraft ??= p.Ac;
        s.DurationSec = p.T - _firstT;

        Motion(p, s);

        if (p.T - _lastUpdate >= 1.0)
        {
            _lastUpdate = p.T;
            SortieUpdated?.Invoke(s);
        }
    }

    private void Kills(Packet p)
    {
        if (p.Aa is not int aa || p.Ag is not int ag) return;
        long sim = p.Sim ?? 0;
        if (sim != _killSim)
        {
            // A new mission: its totals start from zero.
            _killSim = sim;
            _killAa = _killAg = 0;
        }
        int newAa = Math.Max(0, aa - _killAa), newAg = Math.Max(0, ag - _killAg);
        _killAa = Math.Max(_killAa, aa);
        _killAg = Math.Max(_killAg, ag);
        if (_cur == null) return;    // logbook off or no flight yet: just remember the totals

        double t = double.IsNaN(_firstT) ? p.T : Math.Max(p.T, _firstT);
        if (newAa > 0)
        {
            _cur.AirKills += newAa;
            _cur.Events.Add(new SortieEvent(t, EventKind.Kill, newAa == 1 ? "Air-to-air kill" : $"{newAa} air-to-air kills") { Name = "air", Count = newAa });
        }
        if (newAg > 0)
        {
            _cur.GroundKills += newAg;
            _cur.Events.Add(new SortieEvent(t, EventKind.Kill, newAg == 1 ? "Air-to-ground kill" : $"{newAg} air-to-ground kills") { Name = "ground", Count = newAg });
        }
        if (newAa + newAg > 0) SortieUpdated?.Invoke(_cur);
    }

    // Closes the takeoff grade window: writes the grade onto the takeoff event and the sortie.
    private void FinishTakeoff(Sortie s)
    {
        if (_toEvent == null) return;
        bool helo = AircraftNames.IsHelicopter(s.Aircraft);
        var grade = Grades.Takeoff(_toTouched, _toSink, _toG, helo);
        _toEvent.Grade = grade;
        _toEvent.Text += _toTouched
            ? ", settled back onto the ground"
            : $", {Format.FeetPerMinute(_toSink):0} fpm sink below 50 ft, {_toG:0.0} G";
        s.TakeoffGrades.Add(grade);
        _toEvent = null;
    }

    private void Motion(Packet p, Sortie s)
    {
        if (p.Agl is not double agl) return;
        double t = p.T, vs = p.Vs ?? 0, g = p.Gy ?? 1, ias = p.Ias ?? 0;

        _hist.Add((t, agl, vs, g, ias));
        while (_hist.Count > 0 && t - _hist[0].t > 4) _hist.RemoveAt(0);

        if (!_groundKnown)
        {
            // Wait 1.5 s of data before deciding: the first packets after a spawn can be a little off
            // (the Chinook showed a brief spike that made a ramp start look like an air start).
            if (t - _firstT < 1.5) return;
            _groundKnown = true;
            double minAgl = _hist.Min(h => h.agl), maxIas = _hist.Max(h => h.ias), maxVs = _hist.Max(h => Math.Abs(h.vs));
            _onGround = minAgl < 4 && maxIas < 30 && maxVs < 2;
            if (_onGround) _baseline = minAgl;
            s.Events.Add(new SortieEvent(_firstT, EventKind.Info, _onGround ? "Started on the ground" : "Started in the air"));
        }

        if (g > 10 && !_onGround && t - _crashT > 5)
        {
            _crashT = t;
            s.Crashed = true;
            if (_toEvent != null) _toTouched = true;
            s.Events.Add(new SortieEvent(t, EventKind.Crash, $"Impact: {g:0} G at {Format.Feet(agl):0} ft AGL"));
        }

        if (_toEvent != null)
        {
            if (t - _toT > 15) FinishTakeoff(s);
            else
            {
                _toG = Math.Max(_toG, g);
                if (agl < _baseline + 15) _toSink = Math.Max(_toSink, -vs);
            }
        }

        if (_onGround)
        {
            if (agl > _baseline + 3)
            {
                if (_airSince < 0) _airSince = t;
                else if (t - _airSince > 0.5)
                {
                    _onGround = false;
                    _airSince = -1;
                    s.Takeoffs++;
                    FinishTakeoff(s);
                    _toEvent = new SortieEvent(t, EventKind.Takeoff, $"Takeoff at {Format.Knots(ias):0} kt");
                    _toT = t; _toSink = 0; _toG = g; _toTouched = false;
                    s.Events.Add(_toEvent);
                }
            }
            else _airSince = -1;
        }
        else
        {
            bool low = agl < _baseline + 1.5 && Math.Abs(vs) < 1.5;
            if (low)
            {
                if (_groundSince < 0) _groundSince = t;
                else if (t - _groundSince > 1.0)
                {
                    _onGround = true;
                    double td = _groundSince;
                    _groundSince = -1;

                    // Sink rate in the last metres before the wheels settled, and the firmest G around touchdown.
                    var flare = _hist.Where(h => h.t >= td - 3 && h.t <= td && h.agl < _baseline + 2.5).ToList();
                    double sink = flare.Count > 0 ? Math.Max(0, -flare.Min(h => h.vs)) : 0;
                    var around = _hist.Where(h => h.t >= td - 1 && h.t <= td + 1.2).ToList();
                    double gmax = around.Count > 0 ? around.Max(h => h.g) : 1;
                    double tdIas = flare.Count > 0 ? flare[0].ias : ias;

                    // Back on the ground inside the takeoff window: that takeoff was a bounce.
                    if (_toEvent != null) { _toTouched = true; FinishTakeoff(s); }

                    var grade = Grades.Landing(sink, gmax, AircraftNames.IsHelicopter(s.Aircraft));
                    s.Landings++;
                    s.LandingGrades.Add(grade);
                    s.Events.Add(new SortieEvent(td, EventKind.Landing,
                        $"Landing: {Format.FeetPerMinute(sink):0} fpm sink, {gmax:0.0} G, {Format.Knots(tdIas):0} kt") { Grade = grade });
                }
            }
            else _groundSince = -1;
        }
    }
}
