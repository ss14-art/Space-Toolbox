<div align="center">

<img alt="Space-Toolbox" width="520" src="https://raw.githubusercontent.com/space-wizards/asset-dump/3dd3078e49e3a7e06709a6e0fc6e3223d8d44ca2/robust.png">

**Собственный движок для [Open-Space](https://github.com/Russian-Colonial-Marines/open-space) на базе QuietToolbox и RobustToolbox 299.3.0**

[![GitHub](https://img.shields.io/badge/GitHub-Space--Toolbox-24292f?style=for-the-badge&logo=github&logoColor=white)](https://github.com/ss14-art/Space-Toolbox)
[![.NET SDK](https://img.shields.io/badge/.NET%20SDK-10-512bd4?style=for-the-badge&logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Upstream](https://img.shields.io/badge/Upstream-299.3.0-2ea44f?style=for-the-badge&logo=git&logoColor=white)](https://github.com/space-wizards/RobustToolbox)
[![License: AGPL v3](https://img.shields.io/badge/License-AGPL%20v3-blue?style=for-the-badge)](./LICENSE-AGPLv3.TXT)

[О проекте](#о-проекте) · [Основные изменения](#основные-изменения) · [Сборка и тесты](#сборка-и-тесты) · [Ресурсы](#ресурсы) · [Лицензия](#лицензия)

</div>

---

## О проекте

**Space-Toolbox** - форк [QuietToolbox](https://github.com/Trauma-Station/QuietToolbox) и официального [RobustToolbox](https://github.com/space-wizards/RobustToolbox) (`v299.3.0`), подготовленный для игровой сборки [Open-Space](https://github.com/Russian-Colonial-Marines/open-space).

Репозиторий представляет собой **движок** (как BYOND для SS13) и не запускается отдельно без контентного репозитория `open-space`.

## Основные изменения

- **Актуальный upstream (`299.3.0`) + Quiet**: сохранён официальный `Lidgren.Network` с исправлением фрагментации (`5c62ba0f5`), архетипы событий, плотные компоненты и `PlacementSystem`.
- **Обратная совместимость с Open-Space**: сохранена поддержка прототипов с опущенным `shape:` и пустым `!type:PhysShapeAabb` в `FixtureShapeSerializer` без потери оптимизации `#7266`.
- **Физика и производительность**: дельта-репликация скоростей `PhysicsComponent`, пулинг списков островов физики и возврат списков одиночных тел, SIMD `Box2.UnionPerimeter`, ускорение `B2DynamicTree.InsertLeaf`, нулевые накладные расходы `ProfManager` при выключенном профилировщике, кеш фабрики `EntitySessionMessage<T>` и caller-runs в `ParallelManager`.
- **PVS и репликация**: per-pass кеш снимков `FixturesComponent`, обход собственных чанков малого грида, opt-in переиспользование PVS-состояний между сессиями (`net.pvs_share_states = false` по умолчанию, канареечная проверка `net.pvs_share_states_verify`).
- **Надёжность и безопасность протокола**: восстановление `GridFixtureSystem` при исключении в `PostGridSplitEvent`, фикс краша dense-бакета `EntityManager.GetComponent<T>`, защита от будущих PVS ACK, лимиты клиентских CVar и очереди Transfer/Lidgren, повторная проверка прав ViewVariables, серверный фильтр входа `FilterLogin`, `RemoteCommandFilter` и проверки ACZ/Watchdog.

Подробный список перенесённых коммитов, исходных SHA и результатов аудита пяти доноров (`CM`, `Starlight`, `DeepLagoon`, `Lupine`, `CQuarian`) находится в [`OpenSpaceAudit/MANIFEST.md`](./OpenSpaceAudit/MANIFEST.md).

## Сборка и тесты

Нужны [Git](https://git-scm.com/downloads) и [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
git clone --recurse-submodules https://github.com/ss14-art/Space-Toolbox.git
cd Space-Toolbox
dotnet build RobustToolbox.slnx -c Debug
dotnet test RobustToolbox.slnx --no-build -c Debug
```

> [!TIP]
> Для запуска игры подключите `Space-Toolbox` как сабмодуль `RobustToolbox` в репозитории [Open-Space](https://github.com/Russian-Colonial-Marines/open-space) (ветка `engine`) и следуйте инструкции в его `README.md`.

## Ресурсы

| Ресурс | Описание |
| --- | --- |
| [Open-Space](https://github.com/Russian-Colonial-Marines/open-space) | Основной контентный репозиторий. |
| [Space-Toolbox](https://github.com/ss14-art/Space-Toolbox) | Исходный код движка, задачи и PR. |
| [MANIFEST.md](./OpenSpaceAudit/MANIFEST.md) | Манифест версий, аудит доноров и инструкции отката. |
| [Документация SS14](https://docs.spacestation14.io/) | Общая документация по RobustToolbox и SS14. |

## Лицензия

Итоговая сборка **Space-Toolbox**, собственные изменения и перенесённые AGPLv3-компоненты распространяются по лицензии [AGPL-3.0](./LICENSE-AGPLv3.TXT).

Исходные материалы upstream RobustToolbox / QuietToolbox сохраняют оригинальную атрибуцию и уведомления: код после 13 марта 2019 г. - [MIT](./LICENSE-MIT.TXT), код до 13 марта 2019 г. - [GPLv3](./LICENSE-GPLv3.TXT) (совмещено с AGPLv3 по разделу 13 GPLv3), ассеты - [CC-BY-SA 3.0 US](./LICENSE-ASSETS.TXT). Подробности указаны в [`legal.md`](./legal.md) и каталоге `Resources/EngineLicenses`.
