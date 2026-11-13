# Techpark distant — руководство разработчика

> **Прочитай этот файл перед изменением кода, сцены или механик.**
> Здесь описаны архитектура, сквозные потоки данных, ключевые скрипты, правила и подводные камни проекта.

---

## 1. Что это за проект

VR-приложение/стенд **Techpark distant** для Quest (Android). Основной сценарий:

1. Игрок рисует на виртуальном холсте кистью.
2. Нажимает золотой звоночек — рисунок уходит на сервер Google Colab.
3. Сервер обрабатывает изображение нейросетью.
4. Результат скачивается обратно и показывается в `RawImage`.
5. Пока идёт обработка, золотой звоночек удерживается внизу, а над ним висит вращающийся индикатор загрузки.

В проекте также есть вторая (красная) кнопка-звоночек для очистки холста, двери и стандартные XR-механики передвижения.

---

## 2. Стек и настройки

| Параметр | Значение |
|---|---|
| Unity | **2022.3.62f3** |
| Render Pipeline | **URP 14.0.12**, `URP-HighFidelity` |
| XR | XR Interaction Toolkit **2.6.4**, XR Management **4.5.0**, Oculus **4.5.1**, OpenXR **1.14.3** |
| Ввод | Input System (actions), XR Interaction Toolkit |
| UI/текст | uGUI, TextMeshPro 3.0.7 |
| Цветовое пространство | **Linear** |
| Стерео-режим | **MultiPass** (в редакторе) |
| Графика URP | MSAA 4, HDR, SSAO; post-processing на Main Camera выключен |
| Целевая платформа | Android / Quest, ARM64 |
| Основная сцена | `Assets/NewScene/SampleScene.unity` |

Build Settings: `SampleScene` включена; `Assets/MAIN/prefabs/TechPark dist.unity` отключена.

---

## 3. Быстрый старт

1. Открой проект в Unity **2022.3.62f3**.
2. Открой сцену `Assets/NewScene/SampleScene.unity`.
3. Для проверки в редакторе нажми **Play**; для VR — собери APK под Android/Quest.
4. Для работы обработки изображения сервер Colab должен быть запущен, а актуальный ngrok-URL — прописан в `Assets/scripts/ToPNG.cs`.
5. Если менял код/документацию — обнови граф: `graphify update "D:\Techpark distant"`.

> `Test.apk` в корне — старая сборка, не ориентируйся на неё.

---

## 4. Карта сцены и ключевые объекты

Пути могут немного отличаться, если сцену переименовывали; ищи по именам.

| Объект / путь | Роль |
|---|---|
| `XR Origin (Player)` | XR-риг игрока |
| `XR Origin (Player)/Camera Offset/Main Camera` | Основная XR-камера; к ней билбордится индикатор |
| `XR Origin (Player)/.../Left Controller`, `Right Controller` | Контроллеры и руки |
| `XR Interaction Manager`, `Input_Manager`, `*XR_Managers*` | XR-менеджеры и ввод |
| `Predmeti` | Корень интерактивных предметов сцены |
| `Predmeti/Holst` | Холст для рисования |
| `Predmeti/Holst/DrawingSystem` | Система рисования |
| `Predmeti/Holst/DrawingSystem/SavingController` | Объект с `ImageProcessor` и `BellProcessingIndicator` |
| `Predmeti/Holst/.../DrawingCanvas` | Объект с тегом `DrawingCanvas`; его коллайдер ловит луч кисти |
| `Predmeti/Holst/.../RawImage` | Экран, куда выводится обработанная картинка |
| `Predmeti/PAINT/PaintN/DrawPoint` | Кончик кисти с `Brush`, Rigidbody и сферой-триггером; отсюда идёт луч |
| `Predmeti/Holst/.../BrushToCanvasPoint*` | Маркеры кистей (legacy); для рисования по лучу касание больше не нужно |
| `Predmeti/Zvon` | Золотой звоночек; основной триггер обработки |
| `Predmeti/Zvon/Plane` | Корпус звоночка |
| `Predmeti/Zvon/Шляпа` | Верхняя «шляпа» с Animator (bool `isDown`) |
| `Predmeti/Zvon/BallsColider` | Коллайдер-триггер с `ButtonPress` (Num = 1) |
| `Predmeti/Zvon R` | Красный звоночек; обычно `ButtonPress` с Num = 0 (очистка холста) |
| `Door12` | Дверь с `VRDoorController` (открывается в сторону от игрока) |
| `table`, `Canvas`, `UI ...` | Мебель и UI-элементы сцены |

---

## 5. Сквозной поток: рисунок → Colab → результат

```text
Brush (кисть в руке + нажатый курок + луч)
  → DrawTexture.texture (Texture2D 1024×1024, белый холст)
  → ImageProcessor.SaveAndUploadImage()
  → POST /process (PNG)
  → task_id
  → polling GET /status/{task_id}
  → completed
  → GET /output/{task_id} (текстура)
  → RawImage.texture
```

Пока `ImageProcessor.isProcessing == true`:

- повторные нажатия звоночка игнорируются;
- золотой звоночек удерживается внизу;
- над ним показывается индикатор загрузки.

Когда `isProcessing` становится `false`, индикатор исчезает, а звоночек поднимается.

---

## 6. Рисование: `Brush` и `DrawTexture`

### `Assets/Main_2/DrawTexture.cs`

- `static Texture2D texture` — общий холст **1024×1024 RGBA32**, `FilterMode.Point`, изначально белый.
- `static List<Brush> brushes` — все кисти сцены; регистрируются через `Brush.Awake/EnsureInitialized`, удаляются в `OnDestroy()`.
- `Awake()`, `OnEnable()` и `Update()` лениво создают `texture`, если она `null`; `Update()` дополнительно вызывает `EnsureBrushes()`, если список кистей пуст/содержит только `null`. Это защищает от `NullReferenceException` на `texture.Apply()` после перезагрузки домена/статики.
- `Update()` каждый кадр проходит по кистям и рисует отрезки/круги по `pixleDelta`, который `Brush` посчитал через луч; затем вызывает `texture.Apply()`.
- Сам `DrawTexture` **не делает raycast** — он только переносит готовые пиксельные точки в текстуру.
- `newTexture()` создаёт новый белый холст, очищает рисунок и назначает его в `RawImage canvas`.
- `ImageProcessor` читает именно `DrawTexture.texture`.

Важно: `DrawTexture.texture` должна оставаться **readable Texture2D** — иначе `EncodeToPNG()` не сработает.

### `Assets/Main_2/Brush.cs`

- Компонент висит на кончике кисти — объекте `DrawPoint` с `Rigidbody` и сферическим **trigger**-коллайдером.
- Ссылается на `drawingPoint` (legacy-маркер), `InputActionReference triggerLeft/triggerRight`.
- **Рисование идёт по лучу, а не по касанию холста:**
  - origin — `rayOrigin`, если он задан, иначе сам `transform` (кончик `DrawPoint`);
  - направление по умолчанию — **от ручки кисти к кончику**, а не `transform.forward` (у кистей `forward` смотрит поперёк ручки). Это направление вычисляется в `Awake/EnsureInitialized` по центру рендереров родителя и переводится в локальные оси `DrawPoint`;
  - если `rayOrigin` задан вручную, используется его `forward`;
  - `rayDistance` (по умолчанию `10` м), `Physics.RaycastNonAlloc`, `QueryTriggerInteraction.Collide`;
  - игнорируются свой коллайдер, руки (`LeftHand`/`RightHand`/`PlayerHand`) и другие кисти;
  - первый непроигнорированный хит должен быть холстом (объект или его родитель с тегом `DrawingCanvas`); иначе луч считается перекрытым стеной/предметом и рисование не происходит;
  - точка попадания переводится в пиксели **через `RawImage` холста**: `RectTransform.InverseTransformPoint`, затем `rect` → `u/v`, затем `uvRect` → координаты текстуры. Это автоматически учитывает разворот, зеркалирование и смещение визуальной панели; `DrawingCanvas` и `RawImage` могут смотреть в разные стороны;
  - запасной вариант, если `RawImage` не найден: `local.x * 512 / canvasHalfSize + 512`, `local.y * 512 / canvasHalfSize + 512`;
  - `canvasHalfSize` по умолчанию `0.75` — половина локального размера холста (`BoxCollider` 1.5×1.5). Если менять размер холста, поменяй и это поле.
- Рисование разрешено только когда **кисть в руке** (`isTouchedPaint > 0`) и **нажат задний курок** (`triggerValue > triggerThreshold`, порог `0.1`). Курок читается через Input System; для левой/правой руки выбирается соответствующий `InputActionReference`.
- `Palette` по-прежнему определяется триггером сферы: при входе в палитру берётся цвет материала. `isEraser` отключает это поведение.
- `draw`, `moved` и `pixleDelta` — состояние для `DrawTexture`: первое попадание ставит точку, следующие кадры рисуют отрезок от предыдущего пикселя к текущему. При отпускании курка/пропадании луча штрих сбрасывается, чтобы не было линии через весь холст.
- Толщина берётся из `size` каждой кисти, в пикселях текстуры. В сцене Paint1..Paint5 = **4 / 8 / 12 / 16 / 20**; если нужно поменять — правь `size` у соответствующего `DrawPoint`.
- Кисть добавляется в `DrawTexture.brushes` лениво в `EnsureInitialized` (вызывается из `Awake` и `Update`) и удаляется в `OnDestroy()`; `DrawTexture` сам проверяет `draw`/`moved`.
- Старый коллайдер `DrawPoint` оставлен: он нужен для определения руки и палитры. Касаться холста не обязательно — сфера только триггер, без физического столкновения.

Если добавляешь новую кисть/палитру/ластик — сохраняй эту схему тегов и коллайдеров.

---

## 7. Отправка и обработка изображения: `ImageProcessor`

Файл: `Assets/scripts/ToPNG.cs`, класс `ImageProcessor`.

Поля:

- `bool isProcessing` — главный флаг занятости; его читают `ButtonPress`, `BellProcessingIndicator` и индикатор.
- `RawImage targetImage` — куда положить результат.
- `DrawTexture drawTexture` — откуда взять исходный холст.

Метод `SaveAndUploadImage()`:

1. Если `isProcessing` — выходит.
2. **Сразу** ставит `isProcessing = true` **до** запуска корутины, чтобы исключить несколько задач подряд.
3. Запускает `UploadImage()`.

`UploadImage()`:

- проверяет, что `DrawTexture.texture` — читаемая `Texture2D`;
- кодирует PNG и отправляет POST на `/process`;
- парсит `task_id`;
- запускает `CheckStatus(taskId)`.

`CheckStatus(taskId)`:

- опрашивает `/status/{taskId}`;
- использует `WaitForSecondsRealtime` (работает даже при остановленном `Time.timeScale`);
- задержка растёт с `0.75` до `2.5` секунд;
- при `"status":"completed"` запускает `DownloadImage`;
- при `"status":"error"` или ошибке сети сбрасывает `isProcessing = false`.

`DownloadImage(taskId)`:

- скачивает текстуру с `/output/{taskId}`;
- назначает её в `targetImage.texture`;
- сбрасывает `isProcessing = false`.

Серверные адреса сейчас **захардкожены**:

```text
https://superciliary-unconceived-oliver.ngrok-free.dev/process
https://superciliary-unconceived-oliver.ngrok-free.dev/status/{taskId}
https://superciliary-unconceived-oliver.ngrok-free.dev/output/{taskId}
```

При перезапуске Colab/ngrok URL меняется — обнови все три строки в `ToPNG.cs`.
Общего таймаута у цикла опроса нет: если сервер бесконечно отвечает «в процессе», `isProcessing` останется `true`.

Отладочные клавиши в `Update()`:

- `E` — отправить изображение (если не занято);
- `K` — создать новый холст.

---

## 8. Звоночки и индикатор загрузки

### 8.1 `ButtonPress` — `Assets/scripts/ButtonPress.cs`

- Срабатывает по тегам `LeftHand` / `RightHand`.
- Если `imageProcessor.isProcessing` — ничего не делает.
- `Num == 1` → `imageProcessor.SaveAndUploadImage()` (золотой звоночек).
- Иначе → `imageProcessor.drawTexture.newTexture()` (красный звоночек, очистка).
- Включает `Animator.SetBool(parameterName, true)`; по умолчанию `parameterName = "isDown"`.
- В `OnTriggerExit` **не отпускает** кнопку, пока `isProcessing == true`; отпусканием занимается `BellProcessingIndicator` после завершения.

Ссылки `animator` и `imageProcessor` должны быть назначены в инспекторе.

### 8.2 `BellProcessingIndicator` — `Assets/scripts/BellProcessingIndicator.cs`

Компонент висит на `Predmeti/Holst/DrawingSystem/SavingController`.

Ссылки:

- `imageProcessor` — `ImageProcessor`;
- `bellRoot` — `Predmeti/Zvon`;
- fallback-имя `Predmeti/Zvon`.

Логика:

- `Update()` следит за фронтами `IsBusy()` (`imageProcessor.isProcessing` или `debugForceShow`);
- при старте обработки: `spinner.Show()` + `SetBellDown(true)`;
- при завершении: `spinner.Hide()` + `SetBellDown(false)`;
- пока занято — каждый кадр повторно удерживает `isDown = true`;
- находит `Animator` у дочерней `Шляпа`, проверяет наличие bool-параметра `bellDownParameter`;
- вычисляет точку над верхом звоночка по объединённым `Renderer.bounds` и создаёт `ProcessingSpinner` на нужной высоте;
- `AutoCreateAfterSceneLoad()` создаёт индикатор автоматически в любой сцене, где есть `ImageProcessor`, если компонента ещё нет.

Основные поля:

| Поле | По умолчанию | Смысл |
|---|---|---|
| `heightAboveBell` | `0.17` м | высота центра кольца над верхом звоночка |
| `diameter` | `0.24` м | диаметр кольца |
| `spinSpeed` | `120` °/с | вращение по часовой |
| `minArcDegrees` | `30` | минимальная длина дуги |
| `maxArcDegrees` | `300` | максимальная длина дуги |
| `arcCycleDuration` | `2` с | цикл роста/сокращения |
| `tint` | белый | цветовой множитель |
| `fadeInDuration` / `fadeOutDuration` | `0.18` / `0.45` с | появление/исчезновение |
| `lockBellDownWhileProcessing` | `true` | удерживать кнопку внизу |
| `debugForceShow` | `false` | показать индикатор без сервера |

### 8.3 `ProcessingSpinner` и шейдер

`ProcessingSpinner` создаётся в рантайме, не лежит в сцене.

- Кольцо рисуется **процедурно** в шейдере `Assets/Resources/ProcessingSpinner/SpinnerRing.shader` (`Techpark/ProcessingSpinnerRing`); PNG-текстуры нет.
- Квад всегда разворачивается к `Camera.main`: `LateUpdate()` + `Application.onBeforeRender` (важно для VR).
- Вращение — по часовой стрелке (`spinSpeed = +120`).
- Дуга анимируется **как в Google Colab**:
  - фаза роста: хвост стоит, головной конец уезжает вперёд;
  - фаза сокращения: головной конец стоит, хвост догоняет его;
  - затем цикл повторяется.
- В шейдере за это отвечают `_ArcStart` и `_ArcLength`; в C# — `minArcDegrees`, `maxArcDegrees`, `arcCycleDuration`.
- Шейдер прогружается заранее (`PrewarmShader`) одной невидимой отрисовкой, чтобы не было рывка при первом появлении.
- Яркость переводится из sRGB в linear при линейном color space (`ColorSpaceBrightness`).
- Слой/шейдер: `ZWrite Off`, `Cull Off`, `Queue = Transparent`, `target 3.0`; корректно работает в MultiPass и подготовлен под стерео-инстансинг.

Не добавляй кольцо в сцену вручную: оно создаётся `BellProcessingIndicator` и живёт как дочерний объект `Zvon` (`ProcessingSpinner`).

### 8.4 Аниматор «шляпы»

- Контроллер: `Assets/NewScene/Animations/Шляпа.controller`.
- Параметр: bool **`isDown`**.
- Состояния:
  - `New Animation` — кнопка внизу (локальный Y шляпы ≈ `-0.0336`);
  - `New Animation_up` — кнопка вверху (Y = `0`).
- Переходы в обе стороны: `hasExitTime = false`, длительность `0.16 с`.
- Не переименовывай параметр `isDown` без правки `ButtonPress` и `BellProcessingIndicator`.

---

## 9. XR, руки и двери

- `Assets/scripts/AnimateHandController.cs` — читает `gripInputActionReference` и `triggerInputActionReference`, пишет `Grip`/`Trigger` в Animator руки. Требует `Animator` на объекте.
- Теги рук: `LeftHand`, `RightHand`; также есть `PlayerHand`.
- Стандартные XR-механики (перемещение, поворот, телепорт) — из XR Interaction Toolkit Samples; кастомный код для них не нужен.
- `Assets/scripts/VRDoorController.cs`:
  - поля `doorTransform`, `openAngle` (по умолчанию `90`), `speed` (в сцене `1`);
  - по триггеру руки: если дверь закрыта — открывает её в сторону, противоположную игроку; если открыта — закрывает;
  - направление считается по позиции `Main Camera` (голова игрока), с fallback на позицию руки; выбор знака `±openAngle` идёт по центру полотна относительно петли;
  - если `doorTransform` не задан, берётся `transform.parent`;
  - компонент стоит на `House/GameObject/Cube`, а вращается родительский `House/GameObject` с полотном `Door12`.

---

## 10. Теги, слои и физика

Теги проекта (`ProjectSettings/TagManager.asset`):

```text
BrushStroke, HOLST, Eraser, DrawingCanvas, Palette, ButtonPalette,
RightHand, LeftHand, PlayerHand
```

Слой `Holst` (индекс 3) используется для холста.

Правила:

- взаимодействия построены на **тегах + триггер-коллайдерах**;
- если тег потерян/переименован, кисть, палитра, кнопка или дверь перестанут работать;
- `DrawingCanvas` должен иметь коллайдер-триггер и тег `DrawingCanvas`;
- у рук должен быть тег `LeftHand`/`RightHand`;
- у палитры — тег `Palette`.

---

## 11. Сборка и запуск на Quest

1. В Build Settings активна `Assets/NewScene/SampleScene.unity`.
2. Платформа — Android; архитектура — ARM64.
3. Проверь XR-плагины (Oculus/OpenXR) и `XR Origin` в сцене.
4. Сервер Colab должен быть доступен с головного устройства по HTTPS; `localhost` с Quest не работает.
5. Собери APK и установи на устройство.
6. Проверь в шлеме: рисование, отправку, удержание звоночка, индикатор, скачивание результата.

Производительность: проект использует **MultiPass**, а `DrawTexture.Update()` вызывает `texture.Apply()` каждый кадр — при добавлении тяжёлых эффектов/кистей проверяй FPS на устройстве.

---

## 12. Правила и подводные камни

1. **`isProcessing` ставится до корутины** — иначе можно создать несколько задач подряд.
2. **Сбрасывай `isProcessing` на всех путях**: успех, ошибка загрузки, ошибка статуса, ошибка скачивания.
3. **Не отпускай звоночек во время обработки**: это ломает сценарий «кнопка внизу + индикатор». За это отвечают `ButtonPress.OnTriggerExit` и `BellProcessingIndicator`.
4. **Не делай `DrawTexture.texture` нечитаемой** и не заменяй её на `RenderTexture` без переделки `EncodeToPNG`.
5. **Размер холста 1024×1024**; координаты кисти: `local * 512 / canvasHalfSize + 512`, где `canvasHalfSize = 0.75` (половина локального размера холста 1.5×1.5).
6. **URL сервера** — ngrok, меняется при перезапуске Colab. Обновляй все три адреса.
7. **Нет общего таймаута** у опроса статуса; при зависшем сервере кнопка останется внизу.
8. **Не переименовывай** `isDown`, `Predmeti/Zvon`, `SavingController` без обновления ссылок/fallback-имён.
9. **Индикатор — рантайм-объект**; не добавляй его в сцену. Настраивай через `BellProcessingIndicator`/`ProcessingSpinner`.
10. **Шейдер кольца** должен оставаться в `Assets/Resources/ProcessingSpinner/`, иначе `Resources.Load` не найдёт его в билде.
11. **Linear color space**: яркость кольца задаётся в sRGB и переводится в linear; не сравнивай значения материала с цветом в инспекторе напрямую.
12. **MultiPass + прозрачность**: проверяй кольцо в шлеме, а не только в Game view.
13. Известный шум в консоли после доменной перезагрузки: `XRDirectInteractor ... routine is null`. `NullReferenceException` в `Assets/Main_2/DrawTexture.cs:46` лечится ленивой инициализацией `texture`/`brushes` в `DrawTexture.Update`; если он всё же появился — проверь, что `DrawTexture.Update` не закомментирован.
14. **Рисование по лучу**: первый не-рука/не-кисть хит должен иметь тег `DrawingCanvas` (или родителя с этим тегом). Если луч упирается в стену/предмет — рисования нет; это защита от рисования сквозь геометрию. При необходимости ограничь `raycastMask` слоем холста.
15. **Не отключай сферический коллайдер `DrawPoint`**: он нужен для определения руки и палитры; при этом он `trigger` и не мешает рисовать с расстояния.
16. `DrawTexture.Update` рисует по флагам `draw`/`moved`; не добавляй обратно проверку `triggerValue == 0` — состояние уже подготовлено в `Brush`.
17. **Не используй `DrawPoint.forward` как направление луча**: у этих кистей `forward` перпендикулярен ручке. Направление считается от центра рендереров ручки к кончику; ручной `rayOrigin` (контроллер) — если нужно.
18. **Маппинг только через `RawImage`**: `DrawingCanvas` и визуальный `RawImage` могут быть развёрнуты друг относительно друга. Локальные оси `DrawingCanvas` дают зеркало/сдвиг; `RectTransform` + `uvRect` дают правильные координаты.
19. Ленивая инициализация: `DrawTexture` сам создаёт `texture`, если она `null`, и подхватывает кисти, если список пуст. Не полагайся только на `Awake`.

---

## 13. Отладка

- `E` — отправить изображение, `K` — новый холст.
- `BellProcessingIndicator.debugForceShow = true` — показать кольцо и удержать звоночек без сервера.
- `PreviewShowSpinner()` / `PreviewHideSpinner()` — вручную показать/скрыть кольцо.
- Проверка состояния:
  - `Animator.GetBool("isDown")`;
  - имя состояния `New Animation` / `New Animation_up`;
  - локальный Y `Шляпа` (`-0.0336` внизу, `0` вверху);
  - `ProcessingSpinner.IsVisible`, `_alpha`, `_ArcLength`, `_ArcStart`.
- Если кольцо не видно: проверь `Shader.Find`/`Resources.Load`, `fade` и `_alpha`, а также что `Camera.main` существует.
- Если кнопка не поднимается: проверь, что `isProcessing` сбросился и `BellProcessingIndicator` жив.
- Если рисование по лучу не работает: проверь, что `Brush` стоит на `DrawPoint`, `isTouchedPaint > 0`, `triggerValue > triggerThreshold`, луч (по умолчанию от ручки к кончику) попадает в объект с тегом `DrawingCanvas`; при необходимости назначь `rayOrigin` и ограничь/расширь `raycastMask`. Если линия зеркалится — проверь, что маппинг идёт через `RawImage`, а не через локальные оси `DrawingCanvas`.

---

## 14. Graphify и документация

Граф проекта: `graphify-out/graph.json`, отчёт: `graphify-out/GRAPH_REPORT.md`, интерактив: `graphify-out/graph.html`.

Обновление после изменений кода/документации:

```powershell
graphify update "D:\Techpark distant"
```

Этот `README.md` индексируется Graphify как документ: создаются узлы страницы и разделов, поэтому по запросам «как работает звоночек», «поток обработки изображения» и т.п. граф выводит на этот файл.

Полезные команды:

```powershell
graphify query "How does the bell loading indicator work?"
graphify explain "BellProcessingIndicator"
graphify god-nodes
```

Если менял только документацию и не хочешь пересобирать код — всё равно запусти `graphify update`, чтобы обновить doc-узлы.

---

## 15. Быстрый справочник по файлам

| Файл | Назначение |
|---|---|
| `Assets/scripts/ToPNG.cs` | `ImageProcessor`: загрузка PNG, polling, скачивание результата, флаг `isProcessing` |
| `Assets/scripts/ButtonPress.cs` | Триггер звоночка: запуск обработки или очистка холста, `isDown` |
| `Assets/scripts/BellProcessingIndicator.cs` | Удержание звоночка + показ/скрытие индикатора |
| `Assets/scripts/ProcessingSpinner.cs` | Рантайм-кольцо: билборд, вращение, анимация дуги, fade |
| `Assets/Resources/ProcessingSpinner/SpinnerRing.shader` | Процедурный шейдер кольца (`_ArcStart`, `_ArcLength`, радиусы, яркость) |
| `Assets/Main_2/DrawTexture.cs` | Холст 1024×1024; принимает пиксели от `Brush` и рисует их, `newTexture()` |
| `Assets/Main_2/Brush.cs` | Кисть: луч из `DrawPoint`, курок, цвет, размер, координаты холста |
| `Assets/scripts/AnimateHandController.cs` | Анимация пальцев/хвата из Input System |
| `Assets/scripts/VRDoorController.cs` | Открытие двери в сторону от игрока / закрытие по руке |
| `Assets/NewScene/Animations/Шляпа.controller` | Аниматор кнопки звоночка (`isDown`) |
| `Assets/NewScene/SampleScene.unity` | Основная сцена |

---

## 16. Локальная история версий (Git)

Проект лежит в локальном git-репозитории с **авто-коммитами**: после серии
правок (1 минута тишины) состояние само фиксируется в истории, откатиться можно
на любую версию.

```powershell
.\Tools\git-rollback.ps1 -List          # история версий
.\Tools\git-rollback.ps1 -UndoLast      # откат всего проекта на 1 версию назад
.\Tools\git-rollback.ps1 -RestoreFile "Assets/NewScene/SampleScene.unity"
```

Подробности — `Tools\GIT-AUTOCOMMIT.md`. В историю не попадают `Library/`,
`Temp/`, `obj/`, `Logs/`, `UserSettings/`, сборки `*.apk` и `graphify-out/`
(см. `.gitignore`).

**Передача на другой компьютер** — `Tools\TRANSFER.md`: bare-репозиторий на
флешке/сетевой папке (`transfer-project.ps1 -Action push/pull`), bundle одним
файлом или zip исходников. Syncthing/SyncTrayzor с машины удалены.

---

_Последнее обновление: 13.11.2026. При изменении механик обновляй этот файл и граф._
