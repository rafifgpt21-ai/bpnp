# Rencana Teknis: Differential Thrust Steering (N1 KORD-Style Pitch & Yaw + Gimbal Roll)

Dokumen ini merancang fitur **Differential Thrust Steering** (kendali arah Pitch & Yaw berbasis perbedaan throttle antar nozzle/mesin, terinspirasi dari sistem **KORD** roket Soviet **N1**) untuk **BestPartIsNoPart**.

> **Catatan Terminologi:** Berbeda dengan *Thrust Vectoring (TVC)* yang membelokkan arah semburan nozzle (gimbal/vane), mekanisme ini adalah **Differential Thrust Steering** — mengubah *besar gaya dorong* secara asimetris pada nozzle/mesin yang terpisah jaraknya untuk menghasilkan momen torsi Pitch & Yaw, sementara **Gimbal tetap bisa dimanfaatkan khusus untuk Roll** (atau penuh jika diinginkan).

### Tujuan Utama
1. **Toggle ON/OFF Fleksibel:** Bisa dinyalakan/dimatikan kapan saja lewat PAW (Editor & Flight) maupun **Action Group**.
2. **Koordinasi Gimbal Roll Otomatis:** Saat `Diff. Thrust` aktif pada mesin yang memiliki `ModuleGimbal`, gimbal secara default otomatis beralih ke mode **`Roll Only`** (Pitch & Yaw gimbal dinonaktifkan sementara, **Roll gimbal tetap aktif penuh**) dan otomatis **mengembalikan setelan gimbal asli user** saat `Diff. Thrust` dimatikan. Tersedia pula opsi `Full Gimbal Assist` bila user ingin gimbal Pitch/Yaw tetap membantu bersamaan.
3. **Slider `Min Throttle Floor (%)`:** Mengunci batas minimum setiap nozzle/mesin sebagai persentase terhadap throttle aktif saat ini agar **tidak pernah menyentuh 0% throttle** ketika melakukan Pitch atau Yaw.
4. **Terpadu Intra-Cluster & Antar-Engine/Cluster:** Bekerja di dalam 1 cluster (mis. N1 30 nozzle) **sekaligus lintas part/cluster di seluruh kapal** (mis. Falcon Heavy 3-core, booster radial, atau 4 engine `Single (1)` terpisah).
5. **Support Penuh Stock SAS & MechJeb2:** Melalui `ITorqueProvider` dengan pembagian sumbu 3-axis yang bersih (Pitch & Yaw dari Differential Thrust, Roll dari `ModuleGimbal`).
6. **Performa Zero-GC:** Overhead CPU ~0 ms saat mati/idle, nol alokasi memori di `FixedUpdate`.

---

## 1. Gambaran Arsitektur Terpadu (Vessel-Wide + Intra-Cluster)

Satu solver fisika terpadu pada level kapal (`VesselModule`) melihat seluruh nozzle aktif di seluruh part peserta sebagai satu matriks propulsi tunggal.

```mermaid
flowchart TD
    SAS["Stock SAS / MechJeb2 / Input WASD\n(vessel.ctrlState: pitch, yaw, roll)"] --> VM["BPNPDifferentialThrustVesselModule\n(VesselModule — 1 per Vessel)"]
    SAS -->|"Roll (atau Full Assist)"| Gimbal["ModuleGimbal\n(Otomatis Roll-Only saat Diff. Thrust ON;\nkembalikan state asli saat OFF)"]
    CoM["vessel.CoM & vessel.ReferenceTransform"] --> VM
    VM -->|"Kumpulkan semua nozzle aktif\n(rebuild hanya saat onVesselWasModified / Ring Toggle)"| Solver["Unified Differential Thrust Solver\n(Hard Invariant: u_k >= MinThrottleFloor)"]
    Solver -->|"1. Bobot per-nozzle u_k dalam part"| Intra["ClusterAdapterState\nthrustTransformMultipliers[k]"]
    Solver -->|"2. Rata-rata throttle part u_bar_p"| Cross["Harmony Postfix: ModuleEngines.UpdateThrottle\n(Modulasi throttle efektif non-destruktif)"]
    Solver -->|"3. Skala panjang plume opsional"| WF["WaterfallSlotBinding\n(Plume booster otomatis via throttle,\nintra-cluster via localScale.z)"]
    UEC["ModuleBPNPEngineCluster\n(implements ITorqueProvider)"] -->|"Pitch & Yaw nyata, Roll = 0"| SAS
    Gimbal -->|"Roll nyata (Pitch & Yaw = 0 di Roll-Only)"| SAS
```

### Komponen Utama
| Komponen | Lokasi File (Rencana) | Tanggung Jawab |
|---|---|---|
| `BPNPDifferentialThrustVesselModule` | `src/DifferentialThrustVesselModule.cs` | `VesselModule` koordinator lintas part & lintas cluster dalam satu `Vessel`. Menyimpan flat array nozzle/part (zero-GC), membaca `vessel.ctrlState.pitch/yaw`, menghitung $u_{p,k}$ per nozzle & $\bar{u}_p$ per engine. |
| `DifferentialThrustMath` | `src/DifferentialThrustMath.cs` | Fungsi statis murni (zero allocation) untuk proyeksi torsi 3D $(\mathbf{r} \times \hat{\mathbf{d}})$, perhitungan `Min Throttle Floor`, normalisasi `thrustTransformMultipliers`, dan kalkulasi `ITorqueProvider`. |
| `ModuleBPNPEngineCluster` | `src/ModuleBPNPEngineCluster.cs` | Menyimpan kontrol PAW/persisten (`diffThrustEnabled`, `diffThrustMinFloorPct`, `diffThrustPitch`, `diffThrustYaw`, `diffThrustVesselWide`, `diffThrustGimbalRollOnly`, `diffThrustPlumeVisual`), Action Groups, pengelola state gimbal Roll-Only, dan implementasi `ITorqueProvider`. |
| `HarmonyPatches` | `src/HarmonyPatches.cs` | Menambahkan 1 Harmony Postfix ringan pada `ModuleEngines.UpdateThrottle` untuk menerapkan faktor skala throttle per-part $\bar{u}_p \in [f_{\min}, 1.0]$ secara non-destruktif. |
| `ClusterModuleAdapters` | `src/ClusterModuleAdapters.cs` | Helper penulisan cepat `thrustTransformMultipliers`, penyimpanan/pemulihan state `ModuleGimbal` (Roll-Only), dan modulasi opsional panjang plume Waterfall intra-cluster (`WaterfallSlotBinding`). |

> **Cakupan Part:** Karena [BestPartIsNoPart.cfg](file:///D:/Game/ksp-mod-dev/projects/BestPartIsNoPart/GameData/BestPartIsNoPart/Patches/BestPartIsNoPart.cfg) sudah menempelkan `ModuleBPNPEngineCluster` ke semua 132 stack non-SRB engine (termasuk yang berada dalam mode `Single (1)`), **mesin tunggal terpisah pun otomatis dapat berpartisipasi dalam Differential Thrust antar-engine** cukup dengan menyalakan toggle `Diff. Thrust`.

---

## 2. Koordinasi Gimbal untuk Roll (Otomatis & Non-Destruktif)

Ketika sebuah part engine memiliki `ModuleGimbal` (mis. Vector, Mainsail, Raptor-class, RS-25) dan user menyalakan/mematikan **`Diff. Thrust`**:

### Mode Default: `Gimbal: Uncovered + Roll` (`diffThrustGimbalRollOnly = true`)
1. **Saat `Diff. Thrust` dinyalakan (`Off → On`):**
   * Simpan snapshot setelan asli setiap `ModuleGimbal` di part tersebut (`origEnablePitch`, `origEnableYaw`, `origEnableRoll`) dalam bitmask persisten `savedGimbalMask` (aman walau quicksave saat ON!).
   * Deteksi otomatis sumbu mana yang benar-benar tercover lengan momen Differential Thrust (`threshold = max(0.15 m, 15% × sumbu dominan)`):
     * **Contoh setup 1 baris (`Twin (2)` atau 3-core Falcon Heavy sejajar sumbu X):** hanya **Yaw** yang tercover Differential Thrust (`yawCovered = true, pitchCovered = false`). Maka `ModuleGimbal` otomatis mematikan `enableYaw` saja, dan **tetap mengaktifkan `enablePitch` + `enableRoll`**!
     * **Contoh cluster 2D (`Quad`, `Falcon 9 1+8`, `N1 6+24`, `Starship 3+10+20`):** Pitch & Yaw tercover → `ModuleGimbal` otomatis masuk **`Roll Only`** (`enablePitch = false, enableYaw = false, enableRoll = true`).
     * **Contoh setelah booster samping di-decouple (tersisa 1 core di tengah):** baik Pitch maupun Yaw tak lagi punya lengan momen → `ModuleGimbal` otomatis **mengaktifkan kembali Pitch + Yaw + Roll secara real-time di tengah penerbangan**!
   * Tidak pernah membuka paksa `gimbalLock` bila user memang sengaja mengunci gimbal secara manual.
2. **Saat `Diff. Thrust` dimatikan (`On → Off`):**
   * Kembalikan `enablePitch`, `enableYaw`, dan `enableRoll` milik `ModuleGimbal` persis ke nilai asli sebelum `Diff. Thrust` diaktifkan.
3. **Mode Alternatif: `Gimbal: Full Assist` (`diffThrustGimbalRollOnly = false`):**
   * Tidak menyentuh `enablePitch/Yaw/Roll` pada `ModuleGimbal` — gimbal tetap bebas membantu Pitch, Yaw, dan Roll secara paralel bersama Differential Thrust.
4. **Mesin Tanpa `ModuleGimbal` (mis. LV-T30 Reliant, Aerospike, mesin fixed-nozzle N1):**
   * Opsi `Gimbal Mode` otomatis disembunyikan dari PAW; Differential Thrust mengendalikan Pitch & Yaw, sementara Roll ditangani RCS / reaction wheel / fin / vernier.

### Pembagian Sumbu 3-Axis pada Stock SAS & MechJeb2 (`ITorqueProvider`)
| Sumber Torsi (`ITorqueProvider`) | Pitch (`X`) | Roll (`Y`) | Yaw (`Z`) |
|---|---|---|---|
| `ModuleBPNPEngineCluster` (`Diff. Thrust = On`) | Torsi Differential Thrust | `0` | Torsi Differential Thrust |
| `ModuleGimbal` (Mode `Roll Only`) | `0` | Torsi Gimbal Roll (penuh) | `0` |
| **Total dibaca oleh `VesselSAS` & `MechJeb2`** | **Diff. Thrust Pitch** | **Gimbal Roll** | **Diff. Thrust Yaw** |

Hasilnya: **0 konflik antar sumbu, 0 double-counting torsi**, dan PID Stock SAS mengendalikan Pitch, Yaw, serta Roll dengan mulus tanpa osilasi.

---

## 3. Model Matematika Fisika & Jaminan `Min Throttle Floor (%)`

### 3.1 Sumbu Kontrol KSP (Terverifikasi dari `Assembly-CSharp.dll`)
Dalam ruang koordinat `vessel.ReferenceTransform`:
* **`+X` (`Vector3.right`)** = **Pitch** (`vessel.ctrlState.pitch`, `ITorqueProvider` `.x`)
* **`+Y` (`Vector3.up`)** = **Roll** (`vessel.ctrlState.roll`, `ITorqueProvider` `.y` — selalu `0` untuk Differential Thrust)
* **`+Z` (`Vector3.forward`)** = **Yaw** (`vessel.ctrlState.yaw`, `ITorqueProvider` `.z`)

### 3.2 Vektor Torsi per Nozzle (Otomatis Benar di Segala Orientasi & Posisi CoM)
Untuk setiap nozzle aktif $k$ pada part $p$:
$$\mathbf{r}_{p,k} = \text{Ref.InverseTransformPoint}(\mathbf{p}_{p,k}) - \text{Ref.InverseTransformPoint}(\text{vessel.CoM})$$
$$\hat{\mathbf{d}}_{p,k} = \text{Ref.InverseTransformDirection}(-\text{thrustTransform}_{p,k}.\text{forward})$$
$$\boldsymbol{\tau}_{p,k}^{\text{unit}} = \mathbf{r}_{p,k} \times \hat{\mathbf{d}}_{p,k}$$

Komponen yang digunakan: $\tau_x = (\boldsymbol{\tau}_{p,k}^{\text{unit}})_x$ (Pitch) dan $\tau_z = (\boldsymbol{\tau}_{p,k}^{\text{unit}})_z$ (Yaw).
* Otomatis akurat saat **CoM bergeser** seiring berkurangnya bahan bakar.
* Otomatis benar untuk **booster radial terpisah** di orientasi mana pun.
* Otomatis terbalik dengan benar pada **mesin di atas CoM (puller / skycrane)** tanpa tombol invert.

### 3.3 Hukum Modulasi N1 dengan Batas Keras `Min Throttle Floor (%)`
Dari slider user `Min Throttle Floor`:
$$f_{\min,p} = \text{clamp}\!\left(\frac{\text{diffThrustMinFloorPct}_p}{100},\; 0.00,\; 0.95\right)$$

> **Arti fisik `Min Throttle Floor`:** Ini adalah persentase minimum terhadap throttle aktif saat ini. Contoh: jika throttle utama = `80%` dan `Min Throttle Floor = 60%`, maka nozzle sisi berlawanan hanya boleh turun paling rendah ke `60% × 80% = 48%` — **tidak akan pernah menyentuh 0% throttle** akibat manuver Pitch/Yaw.

Langkah di setiap `FixedUpdate`:
1. Baca `c_pitch` dan `c_yaw` dari `vessel.ctrlState` (disaring oleh toggle `diffThrustPitch` / `diffThrustYaw`). Jika keduanya $< 10^{-4}$ → short-circuit ($u_{p,k} = 1.0$).
2. Hitung lengan momen maksimum di grup TVC aktif:
   $$L_x = \max_{p,k} |\tau_{x,p,k}|, \qquad L_z = \max_{p,k} |\tau_{z,p,k}|$$
   *(Guard $L > 0.05\,\text{m}$ mencegah pembagian nol pada mesin tunggal tepat di sumbu pusat.)*
3. Skor keselarasan tiap nozzle:
   $$a_{p,k} = c_{\text{pitch}} \cdot \frac{\tau_{x,p,k}}{L_x} + c_{\text{yaw}} \cdot \frac{\tau_{z,p,k}}{L_z}$$
   *(Tanda `+`/`-` akan dicocokkan langsung dengan konvensi `ModuleGimbal.GimbalRotation` saat implementasi.)*
4. Hitung faktor throttle $u_{p,k}$ (**N1 Throttle-Down Law**):
   * **Sisi pengarah ($a_{p,k} \ge 0$):** tetap penuh $u_{p,k} = 1.0$.
   * **Sisi berlawanan ($a_{p,k} < 0$):** turun proporsional menuju lantai $f_{\min,p}$:
     $$u_{p,k} = 1.0 - (1.0 - f_{\min,p}) \cdot \text{clamp}(-a_{p,k},\; 0,\; 1)$$
   * **Hard Floor Invariant:** $\forall (p,k),\; f_{\min,p} \le u_{p,k} \le 1.0$.

### 3.4 Contoh Numerik (`Min Throttle Floor = 60%`)
| Konfigurasi Roket | Input | Sisi Pengarah | Tengah ($a \approx 0$) | Sisi Berlawanan | Roll |
|---|---|---|---|---|---|
| **N1 Block-A (6C + 24O)** — 1 part cluster | Pitch +100% | Outer atas = **100%** | 6 center = **~95–100%** | Outer bawah = **60%** | Gimbal Roll (jika ada) / RCS |
| **Falcon Heavy (3× 9-engine clusters)** — 3 part terpisah | Yaw +100% | Booster kanan = **100%** | Core tengah (sisi kanan 100%, kiri ~85%) | Booster kiri = **60%** | Gimbal Roll pada ketiga core |
| **4× Engine `Single (1)` Radial** — 4 part terpisah | Pitch +50% | 2 mesin atas = **100%** | — | 2 mesin bawah = **80%** | Gimbal Roll pada keempat mesin |
| **Pitch +100% & Yaw +100% bersamaan** | Diagonal | Kuadran pengarah = **100%** | Kuadran netral = **100%** | Kuadran lawan = **terkunci di 60%** | Gimbal Roll tetap aktif |

---

## 4. Penerapan ke Fisika KSP Secara Non-Destruktif

Untuk setiap part $p$, dari $u_{p,k}$ dihitung rata-rata throttle part:
$$\bar{u}_p = \frac{\sum_{k \in p,\text{aktif}} s_{p,k} \cdot u_{p,k}}{\sum_{k \in p,\text{aktif}} s_{p,k}} \in [f_{\min,p},\; 1.0]$$

1. **Intra-Cluster (`thrustTransformMultipliers`):**
   $$m_{p,k} = \begin{cases} \dfrac{s_{p,k} \cdot u_{p,k}}{\sum_{j \in p,\text{aktif}} s_{p,j} \cdot u_{p,j}} & \text{jika slot } k \text{ aktif} \\[8pt] 0 & \text{jika ring slot } k \text{ dimatikan} \end{cases}$$
   `ModuleEngines.ThrustUpdate()` langsung menerapkan gaya fisik asimetris pada tiap nozzle tanpa torsi palsu.
2. **Antar-Engine / Antar-Cluster (Harmony Postfix `ModuleEngines.UpdateThrottle`):**
   * **TIDAK pernah mengubah `engine.thrustPercentage`** (slider limiter user tetap utuh, quicksave aman, KER/MechJeb tidak berkedip).
   * Mengalikan `currentThrottle` (atau `requestedThrottle`) secara runtime-only dengan $\bar{u}_p$:
     * Konsumsi bahan bakar (`massFlow`) turun akurat sesuai $\bar{u}_p$.
     * **Waterfall antar-booster bereaksi otomatis** (plume booster yang diturunkan otomatis memendek/melemah).
     * Karena $\bar{u}_p \ge f_{\min} > 0$, tidak pernah memicu flameout saat throttle utama $> 0$.
3. **Visual Waterfall Intra-Cluster (Opsional, Ringan):**
   * Pada nozzle di dalam 1 part yang sama, opsi `Plume Length FX` memodulasi `EffectRoot.localScale.z` pada `WaterfallSlotBinding[]` proporsional terhadap $u_{p,k} / \bar{u}_p$ (nol shader/draw-call tambahan).

---

## 5. Desain UI (PAW), Action Groups, & Symmetry

| Kontrol PAW / Action | Tipe | Scene | Rentang / Default | Keterangan |
|---|---|---|---|---|
| `Diff. Thrust Steering` | `UI_Toggle` (`Off` / `On`) | Editor & Flight | Default: `Off` | Toggle utama menyalakan/mematikan Differential Thrust Steering. |
| `Min Throttle Floor` | `UI_FloatRange` | Editor & Flight | `0%` – `95%` (step `5%`), Default: `50%` | Persentase minimum dari throttle aktif saat ini; mencegah menyentuh 0% saat Pitch/Yaw. Tampil saat `Diff. Thrust = On`. |
| `Diff. Thrust Scope` | `UI_Toggle` (`Cluster Only` / `Vessel-Wide`) | Editor & Flight | Default: `Vessel-Wide` | `Vessel-Wide`: bekerja lintas semua engine/cluster peserta di kapal. `Cluster Only`: hanya di dalam part ini. |
| `Gimbal While Active` | `UI_Toggle` (`Full Assist` / `Roll Only`) | Editor & Flight | Default: `Roll Only` | Hanya tampil jika part punya `ModuleGimbal`. Default otomatis mengalihkan gimbal ke **Roll Only** dan mengembalikan state asli saat `Diff. Thrust = Off`. |
| `Diff. Thrust Pitch` | `UI_Toggle` (`Off` / `On`) | Editor & Flight | Default: `On` | Izinkan kendali Pitch via Differential Thrust. |
| `Diff. Thrust Yaw` | `UI_Toggle` (`Off` / `On`) | Editor & Flight | Default: `On` | Izinkan kendali Yaw via Differential Thrust. |
| `Diff. Response Speed` | `UI_FloatRange` (Advanced) | Editor & Flight | `0` (Instan) – `20` /s, Default: `10` | Smoothing respons perubahan throttle diferensial untuk mengurangi jitter SAS. |
| `Plume Length FX` | `UI_Toggle` (Advanced) | Editor & Flight | Default: `On` | Modulasi visual ringan pada panjang plume Waterfall intra-cluster. |
| **Action Groups** | `KSPAction` | Action Groups | — | `Cluster: Toggle Diff. Thrust`, `Cluster: Toggle Diff. Pitch`, `Cluster: Toggle Diff. Yaw`. |

> * Semua pengaturan di Editor otomatis sinkron ke `symmetryCounterparts`.
> * Pada part `Single (1)`, hanya 1 baris toggle `Diff. Thrust Steering` yang tampil saat `Off` agar PAW tetap ringkas; detail slider baru muncul setelah diaktifkan.

---

## 6. Strategi Optimasi Performa (Zero-GC)

1. **0 ms Saat Idle / Off:** Jika tidak ada part dengan `Diff. Thrust = On`, atau tidak ada engine yang menyala, atau `|pitch| < 1e-4 && |yaw| < 1e-4`, loop keluar di 1 cabang `if` (0 alokasi).
2. **Event-Driven Topology Cache:** Daftar part & nozzle peserta hanya di-rebuild saat `GameEvents.onVesselWasModified`, staging/decouple, toggle `Diff. Thrust`, atau perubahan ring shutdown — tidak pernah memanggil `GetComponents` di `FixedUpdate`.
3. **Reusable Flat Arrays:** Seluruh array kerja (`NozzleEntry[]`, `PartEntry[]`, `u[]`) digunakan ulang tanpa alokasi baru setiap frame.
4. **Cached `GetPotentialTorque`:** Nilai torsi potensial `(pos, neg)` dihitung sekali per `FixedUpdate` dan dibaca `O(1)` oleh `VesselSAS` & `MechJeb2`.

---

## 7. Edge Cases & Mitigasi

| Kasus | Mitigasi |
|---|---|
| **Toggle `Diff. Thrust` ON lalu Quicksave → Quickload → Toggle OFF** | State asli `ModuleGimbal` (`origEnablePitch/Yaw/Roll`) disimpan dalam field `[KSPField(isPersistant = true)]`, sehingga setelah quickload lalu mematikan `Diff. Thrust`, gimbal tetap pulih 100% ke setelan semula. |
| **User sengaja mengunci gimbal (`gimbalLock = true`)** | Mode `Roll Only` hanya mengatur `enablePitch/Yaw/Roll`, tidak memaksa membuka `gimbalLock` yang sengaja dikunci user. |
| **Booster di-stage / decouple saat sedang bermanuver** | `onVesselWasModified` langsung me-rebuild daftar nozzle per `Vessel`; booster yang terlepas langsung terpisah dari solver core utama tanpa null reference. |
| **Main throttle = 0%** | Karena $T_{\text{eff}} = T_{\text{cmd}} \cdot u_k$, saat throttle utama `0%` hasil tetap `0%` (mesin tidak menyala sendiri). |
| **Engine dengan `minThrust > 0`** | Memetakan floor efektif terhadap rentang thrust nyata $F / F_{\text{nom}} \ge f_{\min}$ sehingga tidak melanggar lantai minimum. |
| **Ring Shutdown bersamaan dengan `Diff. Thrust`** | Nozzle yang ring-nya mati (`slotActive[s] == false`) dikecualikan dari solver & `GetPotentialTorque` seketika (torsi SAS langsung beradaptasi dari 33 → 13 → 3 mesin). |
| **Multi-mode engine (`MultiModeEngine` / RAPIER)** | Hanya mengikutsertakan `ModuleEngines` yang `isOperational && EngineIgnited && !flameout`. |
| **Mesin tunggal di sumbu pusat sendirian (`L < 0.05m`)** | Guard lengan momen menonaktifkan sumbu tersebut secara aman (bebas `NaN`). |
| **TweakScale & B9PartSwitch aktif bersamaan** | Posisi nozzle `thrustTransform.position` dibaca langsung secara live saat manuver sehingga skala TweakScale & offset B9 selalu akurat. |

---

## 8. Tahap Implementasi & Matriks Uji Runtime (Nanti Saat Dieksekusi)

### Tahap 1 — Core Solver & Harmony Throttle Hook
1. Buat `src/DifferentialThrustMath.cs` dan `src/DifferentialThrustVesselModule.cs`.
2. Tambahkan Harmony Postfix `ModuleEngines.UpdateThrottle` di [HarmonyPatches.cs](file:///D:/Game/ksp-mod-dev/projects/BestPartIsNoPart/src/HarmonyPatches.cs).

### Tahap 2 — Gimbal Roll Coordination, PAW & `ITorqueProvider`
1. Implementasikan `ITorqueProvider`, toggle `Diff. Thrust Steering`, slider `Min Throttle Floor`, koordinasi `Gimbal: Roll Only` + restore persisten, dan Action Groups di [ModuleBPNPEngineCluster.cs](file:///D:/Game/ksp-mod-dev/projects/BestPartIsNoPart/src/ModuleBPNPEngineCluster.cs).
2. Integrasikan per-slot multiplier + opsi visual panjang plume Waterfall di [ClusterModuleAdapters.cs](file:///D:/Game/ksp-mod-dev/projects/BestPartIsNoPart/src/ClusterModuleAdapters.cs).

### Tahap 3 — Matriks Uji Runtime di KSP
1. **Cluster Ber-Gimbal (`Roll Only`):** 9× atau 33× cluster dengan `Diff. Thrust = On`, `Gimbal = Roll Only`, `Min Throttle Floor = 60%`. Verifikasi Pitch & Yaw dikendalikan differential thrust (nozzle tidak bergerak untuk Pitch/Yaw), **Roll tetap menggerakkan gimbal**, dan saat `Diff. Thrust` dimatikan, gimbal Pitch/Yaw langsung kembali normal.
2. **Cluster Non-Gimbal ala N1:** 30× mesin tanpa gimbal (atau `gimbalLock = true`), uji manuver manual & **Stock SAS (Stability Assist / Prograde / Maneuver Hold)**.
3. **Antar-Cluster (Falcon Heavy 3-Core):** 3 part cluster terpisah (`Scope = Vessel-Wide`), verifikasi booster kiri/kanan throttle-down saat Yaw, plume Waterfall booster merespons alami, dan tetap aman saat decouple booster.
4. **Antar-Engine Tunggal:** 4 part `Single (1)` radial terpisah dengan `Diff. Thrust = On` + `Gimbal = Roll Only`.
5. **Verifikasi `Min Throttle Floor` & Quicksave:** Uji diagonal Pitch+Yaw 100% (tidak pernah di bawah floor%), uji main throttle 0% (mati bersih), dan uji quicksave/quickload saat manuver (slider `thrustPercentage` user & restore gimbal tetap utuh).
