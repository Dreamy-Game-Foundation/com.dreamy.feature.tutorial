# Dreamy Tutorial

<!-- DREAMY-QUICKSTART:START -->
## Dùng nhanh

Bản đồ API đọc từ source; xem signature tại file được dẫn trước khi gọi. Các thao tác dưới đây không thay thế hướng dẫn tích hợp hoặc bằng chứng runtime.

- [`TutorialInstaller.RegisterConfig`](Runtime/Installation/TutorialInstaller.cs)
- [`TutorialInstaller.Install`](Runtime/Installation/TutorialInstaller.cs)
- [`TutorialModel.TryAcquirePresentation`](Runtime/Domain/TutorialModel.cs)
- [`TutorialModel.ReleasePresentation`](Runtime/Domain/TutorialModel.cs)
- [`TutorialModel.GetState`](Runtime/Domain/TutorialModel.cs)

**Asmdef:** `Dreamy.Tutorial.Editor`, `Dreamy.Tutorial.Integration.Runtime`, `Dreamy.Tutorial.Runtime`.

**Dependency:** `com.dreamy.core` ≥ 1.2.0, `com.dreamy.dataconfig` ≥ 1.0.1, `com.dreamy.datasave` ≥ 1.0.1, `com.unity.nuget.newtonsoft-json` ≥ 3.2.1, `com.unity.ugui` ≥ 2.0.0, `com.unity.modules.physics` ≥ 1.0.0, `com.dreamy.ui` ≥ 1.1.0, `com.unity.modules.physics2d` ≥ 1.0.0.

Cài dependency trước khi import sample. Khởi tạo tại composition root, truyền dependency xuống consumer; owner giải phóng subscription/tác vụ/handle khi kết thúc. Đọc README đầy đủ để chọn integration/sample đúng owner.
<!-- DREAMY-QUICKSTART:END -->

## Phiên bản 0.3.0 — 2026-11-16

Pending completion/retry thuộc model và giữ được qua presenter reopen/pause trong cùng service lifetime. Bổ sung capability progress/events/diagnostics, signal/condition bridge, input scope lease, timeout theo step, catalog audit và Inspector chỉ đọc. Có bốn mẫu tích hợp puzzle/action/idle/simulation dùng chung runtime. Contract service/view hiện có và save schema version 1 được giữ nguyên; xem [hướng dẫn mở rộng 0.3](Documentation~/extensibility-0.3.md) và [CHANGELOG](CHANGELOG.md).

Pending trong RAM không bảo đảm sống qua process kill; game sở hữu đối soát gameplay không thể lặp lại. Sample mới là ví dụ tích hợp có test, không phải bốn game hoàn chỉnh. Import đúng một bản sample khi nâng cấp, tránh trùng assembly với bản cũ trong Assets/Samples.

## Bắt đầu nhanh

Dễ nhất là bắt đầu bằng một flow tuyến tính, overlay có sẵn và ba completion mode:

| Mode | Cách hoàn thành | Dùng cho |
| --- | --- | --- |
| `Next` | Người chơi bấm Next trên view | Giới thiệu/hướng dẫn đọc |
| `TargetClick` | Bấm target đã đăng ký đúng ID | Button UI hoặc object 2D/3D |
| `HostSignal` | Game xác nhận hành động thành công | Upgrade, placement, hit, objective |

### 1. Tạo catalog

Catalog mặc định đặt tại `Resources/DataConfig/tutorialCatalog.json`. Không tạo nhiều document cùng key. Ví dụ:

```json
{
  "catalogId": "game-tutorial",
  "revision": 1,
  "flows": [{
    "id": "onboarding",
    "allowSkip": true,
    "steps": [
      { "id": "intro", "messageKey": "tutorial.intro", "completionMode": "Next" },
      { "id": "upgrade", "messageKey": "tutorial.upgrade", "completionMode": "HostSignal", "signalKey": "upgrade.confirmed" }
    ]
  }]
}
```

### 2. Cài và bind ở composition root

Trong script root, dùng namespace `Dreamy.Tutorial`; các component Unity thuộc `Dreamy.Tutorial.Integration`. Root đã sở hữu DataConfig/Datasave: gọi `TutorialInstaller.RegisterConfig(dataConfig)` **trước** lần `dataConfig.InitializeAsync(...)` dùng chung. Sau khi config/save sẵn sàng:

```csharp
// dataConfig, datasave, controller, overlay và registry do root/scene cung cấp.
ITutorialService tutorial = TutorialInstaller.Install(
    dataConfig.GetTable<TutorialCatalogConfig>(), datasave, "tutorials");
controller.Initialize(tutorial, overlay, registry);
overlay.ResolveMessage = localization.Resolve; // Resolver của game: string key -> string.
TutorialResult result = tutorial.TryStart("onboarding");
// Root xử lý AlreadyCompleted/AlreadySkipped, SaveFailed hoặc MigrationRequired nếu có.
```

`localization.Resolve` là resolver của host, không phải API localization được package tự tạo. Nếu dùng factory chung, đăng ký concrete view trước rồi gọi overload controller nhận factory; xem phần lifecycle bên dưới. Chỉ có một presenter hoạt động trên mỗi service; không tự tạo presenter thứ hai khi controller đang sở hữu lifecycle. Root unregister service khi teardown.

### 3. Nối gameplay

Khi đã vào bước HostSignal `upgrade`, capture handle **trước** thao tác gameplay; chỉ report sau khi game xác nhận thao tác thành công:

```csharp
using var signal = new TutorialSignalHandle(tutorial, "upgrade.confirmed");
// Thực hiện upgrade tại game; host sở hữu validation và cancellation.
// Sau khi gameplay xác nhận thành công:
TutorialResult result = signal.ReportSuccess();
```

Nếu thao tác async thì giữ handle đến khi có kết quả; callback cũ sau suspend/resume sẽ bị từ chối. SaveFailed không có nghĩa là chạy lại upgrade: nút Retry của presenter lưu lại pending checkpoint theo operation ID. Root xử lý failed start riêng vì lúc đó chưa có active step để hiện overlay.

### 4. Thêm highlight/target khi cần

Gắn adapter và cấu hình cùng `targetId` với JSON: `TutorialUITarget` cho button, `TutorialRectTarget` cho vùng gesture, `TutorialWorldTarget` cho Collider 3D hoặc `TutorialWorldTarget2D` cho Collider2D. Adapter phải có registry/Canvas hoặc camera phù hợp. World click cần EventSystem và PhysicsRaycaster/Physics2DRaycaster tương ứng. Không có target thì bước chờ; recovery do host quyết định.

```json
{ "id": "open-shop", "messageKey": "tutorial.open-shop", "completionMode": "TargetClick", "targetId": "shop-button", "blockOutsideTarget": true }
```

Overlay chỉ lọc UI raycast. Nếu game còn đọc input trực tiếp, nối `TutorialInputGate`/`TutorialInputBinding` với backend input của game. Predicate/count/All/Any, input scope, custom view và analytics đều là khả năng bổ sung; không bắt buộc để chạy flow cơ bản.

### Sample, công cụ và phạm vi

Import đúng **một** bản Tutorial Feature. `TutorialDemo.unity` là demo UI/3D; `TutorialGenreExamples` và `crossGenreCatalog.json` là mẫu bridge puzzle/action/idle/simulation, dùng catalog/save key riêng. Đây là ví dụ tích hợp có test, không phải bốn game hoàn chỉnh. Các bản sample đã import thuộc consumer: nâng cấp có chủ đích, không để hai bộ script/asmdef trùng nhau.

Mở **Tools > Dreamy > Tutorial > Inspector and Catalog Preview** để xem state/pending operation hoặc validate JSON draft. Công cụ hiện chỉ đọc/preview, chưa có visual flow graph hay tự nối gameplay event. Flow tuyến tính dùng được ngay qua config và bridge; branching/concurrent flow chưa được cung cấp.

Kiểm chứng 0.3.0: **56/56 EditMode, 34/34 PlayMode** trong consumer độc lập Unity 6000.4.12f1; sandbox MCP cũng đạt 56/56 EditMode. Xem [Verification](Verification~/README.md). Visual capture chưa xác nhận được uGUI; minimum Unity 6000.0, player/device và input backend thực tế vẫn cần kiểm chứng riêng.

## Phiên bản 0.2.0

Bổ sung custom view qua contract, target world 2D, nhiều focus target và input target độc lập, waiting recovery có timeout và gesture sample. Giữ overload cũ, GUID prefab/scene và save schema. Xem [CHANGELOG](CHANGELOG.md) và [hướng dẫn tích hợp](Documentation~/integration-0.2.md).

Package thuộc Dreamy Game Studio. Hướng dẫn dưới đây mô tả cấu trúc, cách cài vào project và tích hợp ở root/scene.

## Cài package

Minimum khai báo là Unity 6000.0; receipt hiện có chạy trên 6000.4.12f1. Sandbox đã tham chiếu package bằng `file:../LocalPackages/com.dreamy.feature.tutorial`. Project khác dùng Package Manager > + > Install package from disk và chọn package.json, hoặc Git URL của repository nội bộ. Cài cả dependency Dreamy/Git vào manifest của game; version dependency không tự cấu hình registry riêng.

Dependency trực tiếp theo package.json:

- `com.dreamy.core` (1.2.0)
- `com.dreamy.dataconfig` (1.0.1)
- `com.dreamy.datasave` (1.0.1)
- `com.unity.nuget.newtonsoft-json` (3.2.1)
- `com.unity.ugui` (2.0.0)
- `com.unity.modules.physics` (1.0.0)
- `com.unity.modules.physics2d` (1.0.0)
- `com.dreamy.ui` (1.1.0)

## Cấu trúc và asmdef

| Assembly | Reference | Phạm vi |
| --- | --- | --- |
| `Dreamy.Tutorial.Editor` | Dreamy.Tutorial.Runtime, Dreamy.Tutorial.Integration.Runtime, Dreamy.DataConfig.Runtime | Chỉ Editor |
| `Dreamy.Tutorial.Integration.Runtime` | Dreamy.Tutorial.Runtime, UnityEngine.UI, Dreamy.UI.Runtime, Dreamy.UI.Presentation | Runtime |
| `Dreamy.Tutorial.Runtime` | Dreamy.Core.Runtime, Dreamy.DataConfig.Runtime, Dreamy.Datasave.Runtime, Dreamy.UI.Presentation | Runtime |

Trong asmdef của game, thêm assembly chứa API trực tiếp sử dụng. Code bootstrap reference thêm Core/DataConfig/Datasave/Economy theo nhu cầu; code async reference UniTask. Code gọi type sample reference assembly sample. Giữ Editor reference trong asmdef Editor-only.

## Cấu trúc và trách nhiệm

Runtime/Config chứa catalog; Contracts chứa service/view và adapter; Domain chứa quy tắc và state; Installation chứa installer; Persistence xử lý tiến trình lưu. Presentation (nếu có) nối service với view. Samples~ là integration được import vào Assets; game sở hữu UI, gameplay, localization và adapter SDK.

## Cài service ở GameInstaller

Dùng một DataConfig và Datasave dùng chung. Ghép đoạn dưới vào root async; không tạo lại các service trong panel.

```csharp
using Dreamy.Core;
using Dreamy.DataConfig;
using Dreamy.Tutorial;

// dataConfig: instance root đã tạo, chưa initialize.
TutorialInstaller.RegisterConfig(dataConfig);
await dataConfig.InitializeAsync(cancellationToken);
ServiceLocator.Register<IDataConfigService>(dataConfig);
// IDatasaveService và wallet (nếu cần) đã đăng ký trước đây.
ITutorialService service = TutorialInstaller.Install();
```

Với nhiều feature, gọi tất cả RegisterConfig trước một InitializeAsync, rồi mới gọi Install cho từng feature. JSON cần có đúng một Resources/DataConfig/tutorialCatalog.json. Root unregister ITutorialService khi teardown; dispose presenter/subscription theo lifecycle UI.

## Sử dụng và sample

Tạo TutorialTargetRegistry, TutorialOverlay và TutorialController; controller.Initialize(factory, service, overlay, registry), sau đó service.TryStart(flowId) khi target sẵn sàng. TutorialUITarget gắn vào Button; TutorialWorldTarget cần collider/camera rõ ràng, PhysicsRaycaster và EventSystem. HostSignal phải capture StepToken trước action và report token đó sau thành công. Giữ flow/step ID, khai báo migration khi bỏ step; save retry không được thực hiện lại gameplay action. Host xử lý localization và khóa input gameplay; overlay chỉ lọc raycast UI. Sample cần Input System cho EventSystem; mở Generated/TutorialDemo.unity để chạy demo. Tắt ép bootstrap scene khi chạy demo độc lập. Overlay không phải UIPanel.

## Import sample

Mở Window > Package Manager, chọn Dreamy Tutorial > Samples > Import. Unity chép vào Assets/Samples/Dreamy Tutorial/0.3.0/. Chuyển cả folder nếu tùy biến, giữ .meta và reference prefab; không giữ bản script/asmdef hoặc Resources document trùng.

- **Tutorial Feature**: nguồn `Samples~/Tutorial Feature`.
  Assembly `Dreamy.Tutorial.Sample.Runtime` reference Dreamy.Tutorial.Runtime, Dreamy.Tutorial.Integration.Runtime, Dreamy.Datasave.Runtime, UnityEngine.UI.

## Addressables cho HUD/overlay

TutorialOverlay không phải UIPanel. Có thể đặt trực tiếp dưới Canvas và bind/initialize như hướng dẫn trên. Nếu cần tải theo yêu cầu:

1. Đưa prefab của game vào Addressables Group, ví dụ UI Widgets.
2. Đặt Address là UI/TutorialOverlay.prefab và khai báo constant tương ứng trong class UIAddress.
3. Dùng AssetLoader.LoadAsync<GameObject>(address), instantiate dưới Canvas rồi gọi controller.Initialize(factory, service, overlay, registry).
4. Destroy instance khi kết thúc, chỉ unload cache khi không còn consumer. Build content trước khi thử player.

Luồng này cần Dreamy Assets và UniTask ở game. Không truyền type HUD/overlay vào PanelManager.Show<T>(), vì API đó yêu cầu UIPanel subclass.

## Production integration and presenter lifecycle

The editable integration entry point is `TutorialFeatureInstaller` in Samples~. Runtime `TutorialInstaller` remains available for custom UI; games using the supplied views call only the feature installer. All presenters implement the engine-independent `IPanelPresenter` lifecycle in `Dreamy.UI.Presentation`.

```csharp
TutorialFeatureInstaller.RegisterConfig(dataConfig); // Before dataConfig.InitializeAsync.
// After config/save/wallet readiness, using the same factory as other features:
TutorialFeatureInstaller.Install(factory, config, save, view => registry);
// Or reuse a host-owned service: TutorialFeatureInstaller.Install(factory, service, view => registry);
```

Dependencies in this example belong to the composition root. No installer creates an in-memory wallet/save fallback. Model/service own rewards and checkpoints; views only render state and emit intent. Add direct asmdef references to the integration assembly and Dreamy.UI.Presentation wherever their APIs are used.

TutorialOverlay remains a passive non-panel view. TutorialPresenter implements ITickedPanelPresenter. TutorialController keeps the scene-specific Tick/target suspend/resume ownership and delegates presenter creation/disposal to PanelPresenterHost. Initialize it with `(factory, service, overlay, registry)`; supply the resolver used by that overlay when registering. The legacy Initialize overload uses the same host with an explicit local factory. TutorialDemo is retained as a UI/world gameplay scenario fixture, not a second presenter owner.

In the sandbox, GameInstaller installs the service with the existing foundation-tutorials save key; FoundationTutorialAdapter adds the target registry to the created overlay and binds through the shared factory.

Kiểm chứng trực tiếp bằng Unity Test Runner: EditMode assembly `Dreamy.Tutorial.Editor.Tests`; PlayMode assemblies `Dreamy.Tutorial.PlayMode.Tests` và `Dreamy.Tutorial.Sample.Tests` (cần import sample). Bộ kiểm tra tổng Settings có thể bị chặn bởi sample khác; không dùng kết quả đó thay cho test Tutorial. Receipt của đợt nâng cấp được lưu trong `docs/evidence/tutorial-integration` tại sandbox; xem `Verification~/README.md` trong package để biết phạm vi và fingerprint.
