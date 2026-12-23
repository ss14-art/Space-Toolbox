# Space-Toolbox Integration Manifest

Дата фиксации: 2026-12-23
.NET SDK: `10.0.404` (`global.json` Open Space: `10.0.100`, `rollForward: latestFeature`)
ОС: Windows (Docker Engine недоступен из-за виртуализации; все Docker-зависимые проверки пропущены)

## 1. Исходные и целевые ревизии (8 источников)

| ID | Репозиторий | Зафиксированный Ref / SHA |
|---|---|---|
| content (A baseline) | `Russian-Colonial-Marines/open-space` | `0c8e076ee0dcea171332b815fde6cc9a48d472e5` |
| quiet (A baseline gitlink) | `Trauma-Station/QuietToolbox` | `62d7c07fa68b0cd9a1e20bae2e0b05381fa57b04` |
| quiet (head) | `Trauma-Station/QuietToolbox` (`master`) | `915c7873c3947e7e7c3ab3b100ce703e90703469` |
| upstream | `space-wizards/RobustToolbox` (`master`, v299.3.0) | `4d2a65d99dd158c2c50c2a8d5c31d3ef4b9f10c3` |
| cm | `cmss13-devs/RobustToolbox` (`master`) | `1e713f17ebf0aff5bd86886c4de3ccf771e2a577` |
| starlight | `ss14Starlight/RobustToolbox` (`master`) | `f35612191ff8840edf021d71c1b227447f293245` |
| lagoon | `DeepLagoon/RobustToolbox` (`main`) | `57914c6779f9958df53d660f21cae16214be7bdb` |
| lupine | `VanguardControl/Lupine` (`wolfgate/v297`) | `1fb2a7e4f127a04aec3a07ccedcb0b85233ba57c` |
| cquarian | `CQuarian-dev/RobustToolbox` (строгий SHA) | `d50e9ab12019cbca11bb2e8d7a960c9c62ad6577` |

### Вложенные подмодули целевого движка (State B / C)

| Подмодуль | URL | SHA |
|---|---|---|
| `Lidgren.Network/Lidgren.Network` | `https://github.com/space-wizards/lidgren-network-gen3.git` | `5c62ba0f57f5f4216b7287654dfb972a3fe7ea66` |
| `Robust.LoaderApi` | `https://github.com/space-wizards/Robust.LoaderApi.git` | `2b6a7db8d85166b345302e446a8492a213fc92aa` |
| `XamlX` | `https://github.com/space-wizards/XamlX` | `8d9b5a8c670cf410308f85e3914373d848ccf698` |
| `cefglue` | `https://github.com/space-wizards/cefglue.git` | `f8f5135dbcb6d1c1638043966d7a7c620676b5f8` |

Примечание по `Lidgren.Network`: `QuietToolbox` указывал на `Trauma-Station/Lidgren.Network.git` (`91c7089f4`), который отличается от официального `49df307` только BOM. В `UpstreamSync` выбран официальный URL с фиксом фрагментации `5c62ba0f5`.

## 2. Итоги аудита 5 доноров (2 751 запись, 0 pending)

| Донор | Всего | already-present | accepted | blocked-license | donor-specific | superseded-or-reverted | deferred-no-measurement |
|---|---:|---:|---:|---:|---:|---:|---:|
| cm | 447 | 447 | 0 | 0 | 0 | 0 | 0 |
| starlight | 699 | 565 | 10 | 0 | 23 | 48 | 53 |
| lagoon | 664 | 556 | 2 | 0 | 26 | 17 | 63 |
| lupine | 550 | 477 | 10 | 0 | 4 | 14 | 45 |
| cquarian | 391 | 378 | 2 | 0 | 6 | 0 | 5 |
| **Итого** | **2751** | **2423** | **24** | **0** | **59** | **79** | **166** |

Подробные построчные реестры: `cm/ledger.jsonl`, `starlight/ledger.jsonl`, `lagoon/ledger.jsonl`, `lupine/ledger.jsonl`, `cquarian/ledger.jsonl`.

## 3. Принятые донорские патчи (24 коммита, MIT + AGPLv3)

### P0 - Исправления крашей и корректности
1. **DeepLagoon** `ffa6572e3` (`iamasay`) -> `db7f0733c`: восстановление `GridFixtureSystem` после исключения в `PostGridSplitEvent` (`try/finally`, очистка `_isSplitting`, завершение переноса тайлов) + `SplitRecoversFromPostSplitHandlerException`.
2. **DeepLagoon** `9be4065fd` (`iamasay`) -> `d9be35ac7`: исправление краша `EntityManager.GetComponent<T>` / `EntityQuery.GetComponent` при освобождении последнего элемента dense-бакета + тест.
3. **Lupine** `b43898746` (`Gandalf`) -> `56158d02d`: пропуск перемещённых гридов без физического тела в `SharedBroadphaseSystem` вместо исключения каждый тик + `BodilessMovedGrid_Test`.
4. **Lupine** `095277400` (`Gandalf`) -> `19ab37eb8`: защита от повторного сбора одной пары контактов в одном шаге broadphase.
5. **Lupine** `e3babf3c8` (`ImogenOC`) -> `3236792b7`: обход копии списка привязанных сущностей тайла при split/merge гридов + `GridReAnchorEvents_Tests`.

### P0 - Безопасность и устойчивость протокола
6. **Starlight** `5c850cef8` (`Rinary`) -> `629b6b794`: игнорирование будущих PVS ACK (`ackedTick >= curTick`) + `PvsAckValidationTest`.
7. **Starlight** `ca78105e5` (`Rinary`) -> `07421bddc`: лимит очереди клиентских CVar-сообщений (защита от DoS) + `ServerNetConfigurationManagerLimitsTest`.
8. **Starlight** `95c89b082` (`Rinary`) -> `4386e4088`: защита от `InvalidCastException` в `GetClientCvar<T>` при неверном типе от клиента + `ServerNetConfigurationManagerClientCVarsTest`.
9. **Starlight** `988816e3b` (`Rinary`) -> `105bf6f5c`: игнорирование повторного initial resource ACK + `InitialResourceAckTest`.
10. **Starlight** `d8baa3a37` (`Rinary`) -> `5c2983382`: исправление проверки токена Watchdog API + `WatchdogTokenTest`.
11. **Starlight** `5919671c4` (`Rinary`) -> `241345feb`: исправление heartbeat Watchdog API + `WatchdogHeartbeatTest`.
12. **Starlight** `1ab3fa4d2` (`Rinary`) -> `ce1f62f07`: повторная проверка прав доступа ViewVariables при каждом запросе + `ViewVariablesPermissionTest`.
13. **Starlight** `570e82a86` (`Rinary`) -> `aa82e4434` (+ `54ab33faa`): валидация заголовков Transfer-протокола, корректный возврат буферов `ArrayPool` и лимит очереди Lidgren (`MaxQueuedReceiveChunks = 4096`) + `TransferHeaderValidationTest`.
14. **Starlight** `d9d45be13` (`Rinary`) -> `bb27049a6`: исправление проверок ACZ-загрузки + `AczDownloadTest`.

### P1 - Оптимизации производительности
15. **Lupine** `afbdf7aea` (`ImogenOC`) -> `51e34c0cf`: отключение замеров часов и аллокаций в `ProfManager` guards при выключенном профилировщике (~62 000 лишних чтений/с на сервере).
16. **Starlight** `138fe0d98` (`Rinary`) -> `053a28341`: кеширование фабрики `EntitySessionMessage<T>` вместо `MakeGenericType` + `Activator.CreateInstance` на каждое входящее сетевое событие + `SessionNetworkEventTest`.
17. **Lupine** `d17eb577c` (`ImogenOC`) -> `ec3ced52f`: обход собственных чанков малого грида в PVS вместо перебора всех ячеек области видимости.
18. **Lupine** `04caa9e7e` (`ImogenOC`) -> `3fe31ec93`: выполнение собственных батчей вызывающим потоком в блокирующих задачах `ParallelManager` + `ParallelCallerRuns_Test`.
19. **Lupine** `8eba8c9a4` + `77da4cd2d` (`ImogenOC`) -> `ac71ec3e2`, `fc697afc9`: переиспользование сериализованных состояний компонентов PVS между сессиями за один тик (opt-in через `net.pvs_share_states = false` по умолчанию, встроенная верификация 1-из-32 `net.pvs_share_states_verify`, исключены `SessionSpecific` и replay) + `PvsSharedStatesTest`.
20. **Lupine** `d89aa193e` + `f238e5d96` (`ImogenOC`, `Gandalf`) -> `9286d3848`, `0c07979b2`: uncapped LIFO пулинг списков островов физики и возврат списков одиночных тел (`IslandListPool_Test`, `IsolatedBodiesReuseIslandScratchLists`).

### AGPLv3-порты (CQuarian / LuaCorp)
21. **CQuarian** `e53edcff0` (`Covral`) -> `f51e4f0d6`: серверный фильтр входа `FilterLogin` до и после авторизации + `LoginFilterTest`.
22. **CQuarian** `d50e9ab12` (`C_Quarian`) -> `40a503e87`: дельта-репликация только изменённых скоростей `PhysicsComponent` (`SolverVelocityDeltas`, `MovingBodyMatchesClientSnapshotAcrossResync`), PVS-кеш снимков `FixturesComponent` за проход (`FixtureSnapshotsExpireAfterEachSerializationPass`), SIMD `Box2.UnionPerimeter` (`Box2_Test`), ускорение `B2DynamicTree.InsertLeaf` (`B2DynamicTree_Test`), `RemoteCommandFilter` + лимиты `ServerConsoleHost`, профилирование очереди `TaskManager`.

### Интеграционная совместимость Open Space
- `022afba35`: сохранение обратной совместимости `Fixture.Shape` и `FixtureShapeSerializer` (после upstream `#7266`) для прототипов с опущенным `shape:` и пустым `!type:PhysShapeAabb` `ValueDataNode` без потери оптимизации `#7266` на основном пути.

## 4. Лицензионный аудит

- `Space-Toolbox` распространяется под **GNU AGPLv3** (`LICENSE-AGPLv3.TXT` добавлен в корень и `Resources/EngineLicenses/LICENSE-AGPLv3.TXT`, обновлён `legal.md` с сохранением всех upstream-уведомлений MIT, до-2019 GPLv3 по Section 13 и CC-BY-SA 3.0 US).
- Все оригинальные заголовки LuaCorp AGPLv3 и авторство сохранены. `blocked-license` = 0.

## 5. Инструкция отката и публикации

### Откат на исходную пару (State A)
```powershell
git checkout 0c8e076ee0dcea171332b815fde6cc9a48d472e5
git submodule update --init --recursive
```
Версия клиента должна совпадать с этой же ревизией контента и движка (`62d7c07fa68b0cd9a1e20bae2e0b05381fa57b04`).

### Публикация (только после явного решения владельца)
1. Опубликовать ветку `engine-space` из `D:\code\Space-Toolbox` в целевой remote движка.
2. В `D:\code\open-space` обновить URL подмодуля `RobustToolbox` в `.gitmodules` на опубликованный remote, закрепить финальный SHA движка в gitlink и повторить чистый `git clone --recurse-submodules`, `dotnet restore`, `dotnet build`, тесты и `Content.Packaging`.
