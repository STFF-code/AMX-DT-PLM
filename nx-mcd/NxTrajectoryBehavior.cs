// =====================================================================================
// NX MCD Runtime Behavior Code (NX 2512)
// Keep this source ASCII-only: the NX C# compiler may read it with the system code page.
//
// PURPOSE
//   Drives the six-axis arm demo from a CSV trajectory (t_s, q1..q6; seconds, degrees) and
//   mirrors the PLC-controlled extrusion motors when PlcMode is true.
//
// PLC MODE (PlcMode = true; read-only mirror)
//   MCD is a Modbus TCP client and only reads PLC state. The HMI writes the real PLC inputs
//   (M10/M12/M14/M16/M19/M22/M11/M13/M15 and D301/D302/D303/D4/D154); the PLC program owns
//   the output logic. MCD mirrors the resulting state:
//     bevel (SPD_DRIVE): (M10 || M22) && !M18           speed = D301(Hz) * 0.225 deg/s
//     feed  (SPD_FEED) : ((M12 || M22) || M19) && !M18  speed = D302(Hz) * 0.225 deg/s
//     spool (SPD_SPOOL): M14                            speed = D303(Hz) * 0.225 deg/s  [optional, UseSpoolAxis]
//   M18 is produced by the PLC (M16 -> M17 -> T11). MCD reads M18 and does not re-time the pause.
//   M11/M13/M15 direction/enable bits do not drive the MCD gear rotation.
//   The six-axis arm is not controlled by the PLC. Its local demo controls are plain MCD
//   signals (not mapped to Modbus; available in the Runtime Inspector):
//     btn_motion (level): run the arm demo
//     btn_stop   (level): pause the arm demo
//     btn_reset  (edge) : return the arm to its home pose and clear the two toggles above
//   The arm advances only when btn_motion && !btn_stop && !M16.
//   The arm plays APPROACH -> PRINT -> RETREAT -> DONE with smooth lead-in/out. PlayRate
//   applies to the PRINT phase only.
//
// REQUIRED MCD OBJECTS (names must match the Connect strings)
//   PositionControl: POS_J1..POS_J6
//   SpeedControl   : SPD_DRIVE, SPD_FEED
//   MCDSignal BOOL : plc_m10 plc_m12 plc_m14 plc_m16 plc_m18 plc_m19 plc_m22
//   MCDSignal INT  : plc_hz_drive (D301), plc_hz_feed (D302)
//                    optional: plc_hz_spool (D303) and SpeedControl SPD_SPOOL if UseSpoolAxis
//   MCDSignal BOOL (local, not in Modbus): btn_motion btn_stop btn_reset
//
// STANDALONE MODE (PlcMode = false; offline demo)
//   APPROACH -> PRINT -> RETREAT -> DONE runs automatically; gears run at 67.5 deg/s only
//   during PRINT.
// =====================================================================================
using System;
using System.Globalization;
using System.IO;
using NXOpen;
public class UserBehavior : BehaviorDef
{
    // ---------------- user parameters ----------------
    const bool PlcMode = true;                    // true: mirror the real PLC state (read-only); false: standalone demo
    // CSV: t_s, q1..q6 (seconds, degrees). Keep the path ASCII-only (NX C# compiler encoding).
    const string CsvPath = @"D:\Users\stffs\file\AMX-DT-PLM\tools\print-pipeline\output\nx_traj\nx_traj.csv";
    const string DiagPlcPath = @"C:\Users\stffs\nx_hil\diag_plc.txt";
    const double PlayRate = 10.0;                 // PRINT phase speed multiplier (arm demo only)
    const double SpeedPerHz = 0.225;              // deg/s per Hz (360/1600)
    const double MaxGearSpeed = 900.0;            // Speed clamp, deg/s
    const double StandaloneDriveSpeed = 67.5;     // Standalone demo speed: 300 Hz * 0.225 deg/s
    const double StandaloneFeedSpeed = 67.5;      // Standalone demo speed
    // Optional fiber-spool axis: set true only after creating SpeedControl SPD_SPOOL
    // and MCD signal plc_hz_spool (D303, Word).
    const bool UseSpoolAxis = true;
    // Start the local arm demo automatically on Play (sets btn_motion=true, btn_stop=false).
    // HMI pause (M16) still pauses and resumes it; Stop then Play replays from home.
    // Set false to control btn_motion / btn_stop manually in the Runtime Inspector.
    const bool TwinAutoStart = true;
    // Speed limit of each PositionControl (same unit as Position).
    // Must be > 0; with 0 the servo stays locked at its current position.
    const double AxisMoveSpeed = 360.0;
    // Smooth lead-in/out: saved home pose -> CSV row 0, and last row -> home pose.
    // Each joint follows a cubic smoothstep. Durations use raw simulation dt (not PlayRate).
    const double ApproachSeconds = 2.5;
    const double RetreatSeconds = 2.5;
    // NXOpen runtime API angles are in radians; CSV and constants above are in degrees.
    const double Deg2Rad = Math.PI / 180.0;
    // Per-axis sign correction. Change only if an axis turns the wrong way.
    static readonly double[] AxisSign = new double[] { 1, 1, 1, 1, 1, 1 };
    // ---------------- runtime objects ----------------
    PositionControl[] m_pos = new PositionControl[6];
    SpeedControl m_spdDrive, m_spdFeed, m_spdSpool;
    // PLC state read from the real PLC (Modbus TCP client; all are inputs to MCD).
    //   Coils (0-based address = M number): M10 M12 M14 M16 M18 M19 M22
    //   Holding registers (D number)       : D301 bevel Hz, D302 gear Hz, D303 spool Hz (optional)
    MCDSignal m_m10, m_m12, m_m14, m_m16, m_m18, m_m19, m_m22;
    MCDSignal m_hzDrive, m_hzFeed, m_hzSpool;
    // Local arm-demo controls (not mapped to Modbus; toggle in the Runtime Inspector).
    MCDSignal m_twinMotion, m_twinPause, m_twinReset;
    // ---------------- trajectory cache ----------------
    double[] m_t;            // seconds from 0
    double[][] m_q;          // m_q[joint][row] degrees
    int m_n;
    double m_tEnd;
    double m_simT;
    bool m_loaded;
    // Arm phase: 0=IDLE (hold home) 1=APPROACH 2=PRINT 3=RETREAT 4=DONE (hold home).
    // Pause is a gate, not a state.
    const int ST_IDLE = 0;
    const int ST_APPROACH = 1;
    const int ST_PRINT = 2;
    const int ST_RETREAT = 3;
    const int ST_DONE = 4;
    int m_state;
    double[] m_homeRad = new double[6];   // saved/home pose in radians (read from PositionControl.Position before any target)
    double m_phaseT;                      // 0..1 progress inside APPROACH or RETREAT
    // Runtime state
    bool m_prevTwinReset;
    double m_lastGearDrive = -1.0, m_lastGearFeed = -1.0, m_lastGearSpool = -1.0;
    bool m_firstStep = true;
    int m_steps = 0;
    string m_lastPlcDiag = "";
    // ---------------- callbacks ----------------
    public override void Define(IDefinitionContext access)
    {
        access.Connect("POS_J1", out m_pos[0]);
        access.Connect("POS_J2", out m_pos[1]);
        access.Connect("POS_J3", out m_pos[2]);
        access.Connect("POS_J4", out m_pos[3]);
        access.Connect("POS_J5", out m_pos[4]);
        access.Connect("POS_J6", out m_pos[5]);
        access.Connect("SPD_DRIVE", out m_spdDrive);
        access.Connect("SPD_FEED", out m_spdFeed);
        if (PlcMode)
        {
            access.Connect("plc_m10", out m_m10);
            access.Connect("plc_m12", out m_m12);
            access.Connect("plc_m14", out m_m14);
            access.Connect("plc_m16", out m_m16);
            access.Connect("plc_m18", out m_m18);
            access.Connect("plc_m19", out m_m19);
            access.Connect("plc_m22", out m_m22);
            access.Connect("plc_hz_drive", out m_hzDrive);
            access.Connect("plc_hz_feed", out m_hzFeed);
            if (UseSpoolAxis)
            {
                access.Connect("SPD_SPOOL", out m_spdSpool);
                access.Connect("plc_hz_spool", out m_hzSpool);
            }
            access.Connect("btn_motion", out m_twinMotion);
            access.Connect("btn_stop", out m_twinPause);
            access.Connect("btn_reset", out m_twinReset);
        }
    }
    public override void Start(IRuntimeContext context)
    {
        m_state = 0;
        m_simT = 0.0;
        m_loaded = false;
        m_prevTwinReset = false;
        m_lastGearDrive = m_lastGearFeed = m_lastGearSpool = -1.0;
        m_firstStep = true;
        m_steps = 0;
        m_phaseT = 0.0;
        for (int i = 0; i < 6; i++) m_homeRad[i] = 0.0;
        string diag = "CsvPath=" + CsvPath + "\r\n";
        try { diag += "FileExists=" + File.Exists(CsvPath) + "\r\n"; } catch { }
        try
        {
            string dir = Path.GetDirectoryName(CsvPath);
            diag += "Dir=" + dir + " exists=" + Directory.Exists(dir) + "\r\n";
            if (Directory.Exists(dir)) diag += "Files=" + string.Join(",", Directory.GetFiles(dir)) + "\r\n";
        }
        catch (Exception ex2) { diag += "DirErr=" + ex2.GetType().Name + ": " + ex2.Message + "\r\n"; }
        try { LoadCsv(); } catch (Exception ex) { m_loaded = false; diag += "EXCEPTION: " + ex.GetType().Name + ": " + ex.Message + "\r\n"; }
        diag += "loaded=" + m_loaded + " n=" + m_n + " tEnd=" + m_tEnd + " state=" + m_state + "\r\n";
        diag += "plcMode=" + PlcMode + "\r\n";
        try { File.WriteAllText(@"C:\Users\stffs\nx_hil\diag.txt", diag); } catch { }
        if (PlcMode)
        {
            try
            {
                File.WriteAllText(DiagPlcPath,
                    "start PlcMode=true (read-only PLC mirror); null? m10=" + (m_m10 == null) + " m12=" + (m_m12 == null) +
                    " m14=" + (m_m14 == null) + " m16=" + (m_m16 == null) + " m18=" + (m_m18 == null) +
                    " m19=" + (m_m19 == null) + " m22=" + (m_m22 == null) +
                    " hzDrive=" + (m_hzDrive == null) + " hzFeed=" + (m_hzFeed == null) +
                    " btn_motion=" + (m_twinMotion == null) + " btn_stop=" + (m_twinPause == null) + " btn_reset=" + (m_twinReset == null) +
                    " spool=" + (m_spdSpool == null) + "/" + (m_hzSpool == null) + "\r\n");
            }
            catch { }
            m_lastPlcDiag = "";
            if (TwinAutoStart)
            {
                if (m_twinPause != null) m_twinPause.BoolValue = false;
                if (m_twinMotion != null) m_twinMotion.BoolValue = true;
            }
        }
        // Activate the axes only if the trajectory loaded; otherwise leave them alone
        // (free rigid bodies would keep swinging).
        if (!m_loaded) return;
        int mapped = 0;
        for (int i = 0; i < 6; i++) { if (m_pos[i] != null) mapped++; }
        try { File.AppendAllText(@"C:\Users\stffs\nx_hil\diag.txt", "mappedPos=" + mapped + " spdDrive=" + (m_spdDrive != null) + " spdFeed=" + (m_spdFeed != null) + "\r\n"); } catch { }
        try
        {
            string axs = "";
            for (int i = 0; i < 6; i++)
                axs += " J" + (i + 1) + "=" + ((m_pos[i] != null && m_pos[i].Axis != null) ? "ok" : "NULL");
            axs += " spdDriveAxis=" + ((m_spdDrive != null && m_spdDrive.Axis != null) ? "ok" : "NULL");
            axs += " spdFeedAxis=" + ((m_spdFeed != null && m_spdFeed.Axis != null) ? "ok" : "NULL");
            File.AppendAllText(@"C:\Users\stffs\nx_hil\diag.txt", "axes:" + axs + "\r\n");
        }
        catch (Exception ex3)
        {
            try { File.AppendAllText(@"C:\Users\stffs\nx_hil\diag.txt", "axesErr=" + ex3.GetType().Name + ": " + ex3.Message + "\r\n"); } catch { }
        }
        // PositionControl.Speed is the speed limit of the position servo.
        // With 0 the axis stays locked at its current position and never moves.
        for (int i = 0; i < 6; i++)
        {
            if (m_pos[i] == null) continue;
            // Capture the saved/home pose before writing any target.
            // PositionControl.Position is wrapped to [0, 2*PI); WrapToPi gives (-PI, PI].
            try { m_homeRad[i] = WrapToPi(m_pos[i].Position); } catch { m_homeRad[i] = 0.0; }
            m_pos[i].Speed = AxisMoveSpeed * Deg2Rad;
            m_pos[i].LimitAcceleration = false;
            m_pos[i].LimitJerk = false;
            m_pos[i].LimitForceTorque = false;
            m_pos[i].Active = true;
        }
        if (m_spdDrive != null) { m_spdDrive.Active = true; m_spdDrive.Speed = 0.0; }
        if (m_spdFeed != null) { m_spdFeed.Active = true; m_spdFeed.Speed = 0.0; }
        if (m_spdSpool != null) { m_spdSpool.Active = true; m_spdSpool.Speed = 0.0; }
        try
        {
            string hm = "";
            for (int i = 0; i < 6; i++) hm += " J" + (i + 1) + "=" + m_homeRad[i].ToString("F4", CultureInfo.InvariantCulture);
            File.AppendAllText(@"C:\Users\stffs\nx_hil\diag.txt", "home_rad:" + hm + "\r\n");
        }
        catch { }
        // Hold the saved pose at Start; do not jump to the first CSV row.
        ApplyHome();
        if (!PlcMode)
        {
            // Standalone mode: start with the smooth APPROACH; gears turn on only during PRINT.
            m_state = ST_APPROACH;
            m_phaseT = 0.0;
            m_simT = 0.0;
        }
    }
    public override void Step(IRuntimeContext context, double dt)
    {
        if (!m_loaded) return;
        m_steps++;
        if (m_firstStep)
        {
            m_firstStep = false;
            try
            {
                double p0 = (m_pos[0] != null) ? m_pos[0].Position : -99999.0;
                File.WriteAllText(@"C:\Users\stffs\nx_hil\diag_step.txt",
                    "firstStep dt=" + dt.ToString(CultureInfo.InvariantCulture) + " state=" + m_state +
                    " simT=" + m_simT.ToString(CultureInfo.InvariantCulture) +
                    " pos0=" + p0.ToString(CultureInfo.InvariantCulture) +
                    " m_pos0_null=" + (m_pos[0] == null) + "\r\n");
            }
            catch { }
        }
        if (PlcMode)
        {
            bool m10 = SigBool(m_m10);
            bool m12 = SigBool(m_m12);
            bool m14 = SigBool(m_m14);
            bool m16 = SigBool(m_m16);
            bool m18 = SigBool(m_m18);
            bool m19 = SigBool(m_m19);
            bool m22 = SigBool(m_m22);
            // PLC output logic (print-head.gxw steps 340/353/377):
            //   Y001 / PLSY D301 : (M10 || M22) && !M18            -> bevel / stir (BevelGear1)
            //   Y003 / PLSY D302 : ((M12 || M22) || M19) && !M18   -> feed Gear1 (M19 = fast-feed branch)
            //   Y002 / PLSY D303 : M14                             -> fiber spool (optional SPD_SPOOL)
            // M18 is the PLC-derived pause gate (M16 -> M17 -> T11). Read it; do not time it here.
            bool bevelAllowed = (m10 || m22) && !m18;
            bool gearAllowed = ((m12 || m22) || m19) && !m18;
            bool spoolAllowed = m14;
            int hzBevel = SigInt(m_hzDrive);
            int hzGear = SigInt(m_hzFeed);
            if (hzBevel < 0) hzBevel = 0;
            if (hzGear < 0) hzGear = 0;
            double targetBevel = bevelAllowed ? hzBevel * SpeedPerHz : 0.0;
            double targetGear = gearAllowed ? hzGear * SpeedPerHz : 0.0;
            SetGearSpeeds(targetBevel, targetGear);
            int hzSpool = SigInt(m_hzSpool);
            if (hzSpool < 0) hzSpool = 0;
            double targetSpool = spoolAllowed ? hzSpool * SpeedPerHz : 0.0;
            SetSpoolSpeed(targetSpool);
            bool bReset = SigBool(m_twinReset);
            if (bReset && !m_prevTwinReset)
            {
                // Arm demo reset only: gears keep following the PLC.
                m_state = ST_IDLE;
                m_phaseT = 0.0;
                m_simT = 0.0;
                ApplyHome();
                if (m_twinMotion != null) m_twinMotion.BoolValue = false;
                if (m_twinPause != null) m_twinPause.BoolValue = false;
            }
            m_prevTwinReset = bReset;
            string dbg = "M10=" + m10 + " M12=" + m12 + " M14=" + m14 + " M16=" + m16 + " M18=" + m18 + " M19=" + m19 + " M22=" + m22 +
                         " D301=" + hzBevel + " D302=" + hzGear + " D303=" + hzSpool +
                         " | bevel=" + bevelAllowed + " gear=" + gearAllowed + " spool=" + spoolAllowed +
                         " | armState=" + m_state;
            if (dbg != m_lastPlcDiag)
            {
                m_lastPlcDiag = dbg;
                try { File.AppendAllText(DiagPlcPath, m_simT.ToString(CultureInfo.InvariantCulture) + "  " + dbg + "\r\n"); } catch { }
            }
        }
        bool advancing = true;
        if (PlcMode)
        {
            // Arm demo: local run/pause switches plus PLC pause (raw M16).
            // The arm is not controlled by the PLC.
            bool twinMotion = SigBool(m_twinMotion);
            bool twinPause = SigBool(m_twinPause);
            bool pausedByPlc = SigBool(m_m16);
            advancing = twinMotion && !twinPause && !pausedByPlc;
        }
        if (advancing) Advance(dt);
        if (!PlcMode)
        {
            double gs = (m_state == ST_PRINT) ? StandaloneDriveSpeed : 0.0;
            SetGearSpeeds(gs, gs);
        }
    }
    public override void Stop(IRuntimeContext context)
    {
        try
        {
            File.WriteAllText(@"C:\Users\stffs\nx_hil\diag_stop.txt",
                "steps=" + m_steps + " simT=" + m_simT.ToString(CultureInfo.InvariantCulture) + " state=" + m_state + "\r\n");
            string angs = "";
            for (int i = 0; i < 6; i++)
            {
                HingeJoint hj = (m_pos[i] != null && m_pos[i].Axis != null) ? (m_pos[i].Axis as HingeJoint) : null;
                angs += " J" + (i + 1) + "=" + (hj != null ? hj.Angle.ToString("F4", CultureInfo.InvariantCulture) : "n/a");
            }
            File.AppendAllText(@"C:\Users\stffs\nx_hil\diag_stop.txt", "angle_rad:" + angs + "\r\n");
        }
        catch { }
        if (m_spdDrive != null) m_spdDrive.Speed = 0.0;
        if (m_spdFeed != null) m_spdFeed.Speed = 0.0;
        if (m_spdSpool != null) m_spdSpool.Speed = 0.0;
    }
    public override void Refresh(IRuntimeContext context) { }
    public override void Repaint() { }
    // ---------------- helpers ----------------
    static bool SigBool(MCDSignal s) { return (s != null) && s.BoolValue; }
    static int SigInt(MCDSignal s) { return (s == null) ? 0 : s.IntValue; }
    // Wrap an angle in radians to (-PI, PI]. PositionControl / HingeJoint readback is in [0, 2*PI).
    static double WrapToPi(double a)
    {
        a = a % (2.0 * Math.PI);
        if (a > Math.PI) a -= 2.0 * Math.PI;
        if (a <= -Math.PI) a += 2.0 * Math.PI;
        return a;
    }
    // Cubic smoothstep 3u^2 - 2u^3 after clamping to [0, 1].
    static double Smooth01(double u)
    {
        if (u <= 0.0) return 0.0;
        if (u >= 1.0) return 1.0;
        return u * u * (3.0 - 2.0 * u);
    }
    void ApplyHome()
    {
        for (int i = 0; i < 6; i++)
        {
            PositionControl pc = m_pos[i];
            if (pc == null) continue;
            pc.Position = m_homeRad[i];
        }
    }
    // APPROACH: saved home pose to CSV row 0 (radians).
    void BlendHomeToFirst(double s)
    {
        for (int i = 0; i < 6; i++)
        {
            PositionControl pc = m_pos[i];
            if (pc == null) continue;
            double[] q = m_q[i];
            double target0 = AxisSign[i] * q[0] * Deg2Rad;
            pc.Position = m_homeRad[i] + (target0 - m_homeRad[i]) * s;
        }
    }
    // RETREAT: CSV last row to saved home pose (radians).
    void BlendLastToHome(double s)
    {
        for (int i = 0; i < 6; i++)
        {
            PositionControl pc = m_pos[i];
            if (pc == null) continue;
            double[] q = m_q[i];
            double last = AxisSign[i] * q[m_n - 1] * Deg2Rad;
            pc.Position = last + (m_homeRad[i] - last) * s;
        }
    }
    // Advance the arm phase machine by dt (raw simulation time).
    void Advance(double dt)
    {
        if (m_state == ST_IDLE) { m_state = ST_APPROACH; m_phaseT = 0.0; m_simT = 0.0; }
        if (m_state == ST_APPROACH)
        {
            if (ApproachSeconds <= 1e-6) m_phaseT = 1.0;
            else m_phaseT += dt / ApproachSeconds;
            if (m_phaseT >= 1.0) { m_phaseT = 1.0; m_state = ST_PRINT; m_simT = 0.0; Apply(0.0); }
            else BlendHomeToFirst(Smooth01(m_phaseT));
        }
        else if (m_state == ST_PRINT)
        {
            m_simT += dt * PlayRate;
            if (m_simT >= m_tEnd)
            {
                m_simT = m_tEnd;
                Apply(m_simT);
                m_state = ST_RETREAT;
                m_phaseT = 0.0;
            }
            else Apply(m_simT);
        }
        else if (m_state == ST_RETREAT)
        {
            if (RetreatSeconds <= 1e-6) m_phaseT = 1.0;
            else m_phaseT += dt / RetreatSeconds;
            if (m_phaseT >= 1.0) { m_phaseT = 1.0; BlendLastToHome(1.0); m_state = ST_DONE; }
            else BlendLastToHome(Smooth01(m_phaseT));
        }
        // ST_DONE: hold home targets.
    }
    // Write drive/feed speeds (deg/s) with clamping; update only on change.
    void SetGearSpeeds(double sDrive, double sFeed)
    {
        if (sDrive > MaxGearSpeed) sDrive = MaxGearSpeed;
        if (sDrive < 0.0) sDrive = 0.0;
        if (sFeed > MaxGearSpeed) sFeed = MaxGearSpeed;
        if (sFeed < 0.0) sFeed = 0.0;
        if (Math.Abs(sDrive - m_lastGearDrive) > 1e-9)
        {
            m_lastGearDrive = sDrive;
            if (m_spdDrive != null) m_spdDrive.Speed = sDrive * Deg2Rad;
        }
        if (Math.Abs(sFeed - m_lastGearFeed) > 1e-9)
        {
            m_lastGearFeed = sFeed;
            if (m_spdFeed != null) m_spdFeed.Speed = sFeed * Deg2Rad;
        }
    }
    // Write spool speed (deg/s) when the optional spool axis is enabled.
    void SetSpoolSpeed(double sSpool)
    {
        if (!UseSpoolAxis) return;
        if (sSpool > MaxGearSpeed) sSpool = MaxGearSpeed;
        if (sSpool < 0.0) sSpool = 0.0;
        if (Math.Abs(sSpool - m_lastGearSpool) > 1e-9)
        {
            m_lastGearSpool = sSpool;
            if (m_spdSpool != null) m_spdSpool.Speed = sSpool * Deg2Rad;
        }
    }
    // Load CSV: optional "t_s" header, then rows of t_s,q1..q6; blank and '#' lines are skipped.
    void LoadCsv()
    {
        string[] lines = File.ReadAllLines(CsvPath);
        int start = 0;
        if (lines.Length > 0)
        {
            string h = lines[0].TrimStart('\uFEFF').Trim();
            if (h.StartsWith("t_s")) start = 1;
        }
        int rows = 0;
        for (int i = start; i < lines.Length; i++)
            if (!string.IsNullOrWhiteSpace(lines[i]) && !lines[i].StartsWith("#")) rows++;
        if (rows < 2) return;
        m_n = rows;
        m_t = new double[m_n];
        m_q = new double[6][];
        for (int k = 0; k < 6; k++) m_q[k] = new double[m_n];
        int r = 0;
        for (int i = start; i < lines.Length; i++)
        {
            string ln = lines[i];
            if (string.IsNullOrWhiteSpace(ln) || ln.StartsWith("#")) continue;
            string[] c = ln.Split(',');
            if (c.Length < 7) continue;
            double tv;
            if (!double.TryParse(c[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tv)) continue;
            m_t[r] = tv;
            bool ok = true;
            for (int k = 0; k < 6; k++)
            {
                double v;
                if (!double.TryParse(c[1 + k].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) { ok = false; break; }
                m_q[k][r] = v;
            }
            if (ok) r++;
        }
        if (r < 2) return;
        if (r < m_n)
        {
            m_n = r;
            Array.Resize(ref m_t, m_n);
            for (int k = 0; k < 6; k++) Array.Resize(ref m_q[k], m_n);
        }
        m_tEnd = m_t[m_n - 1];
        if (!(m_tEnd > 0.0)) return;
        m_loaded = true;
    }
    // Write interpolated position targets for trajectory time t (seconds).
    void Apply(double t)
    {
        int n = m_n;
        if (n <= 0) return;
        if (t <= m_t[0]) { SetTargets(0, 0, 0.0); return; }
        if (t >= m_t[n - 1]) { SetTargets(n - 1, n - 1, 0.0); return; }
        int lo = 0, hi = n - 1;
        while (hi - lo > 1)
        {
            int mid = lo + ((hi - lo) >> 1);
            if (m_t[mid] <= t) lo = mid; else hi = mid;
        }
        double span = m_t[hi] - m_t[lo];
        double u = (span > 0.0) ? (t - m_t[lo]) / span : 0.0;
        if (u < 0.0) u = 0.0;
        if (u > 1.0) u = 1.0;
        SetTargets(lo, hi, u);
    }
    // Linear interpolation between rows ia and ib; writes radians to PositionControl.
    void SetTargets(int ia, int ib, double u)
    {
        for (int i = 0; i < 6; i++)
        {
            PositionControl pc = m_pos[i];
            if (pc == null) continue;
            double deg = m_q[i][ia] + (m_q[i][ib] - m_q[i][ia]) * u;
            pc.Position = AxisSign[i] * deg * Deg2Rad;
        }
    }
}