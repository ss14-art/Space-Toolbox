# cmss13-devs / master

[cmss13-devs/RobustToolbox](https://github.com/cmss13-devs/RobustToolbox/tree/1e713f17ebf0aff5bd86886c4de3ccf771e2a577), pin 1e713f17ebf0aff5bd86886c4de3ccf771e2a577. Ветку перепроверили через git ls-remote. Quiet gitlink 62d7c07fa68b0cd9a1e20bae2e0b05381fa57b04, Quiet master 915c7873c3947e7e7c3ab3b100ce703e90703469, официальный master 4d2a65d99dd158c2c50c2a8d5c31d3ef4b9f10c3. Общий предок с исходным Quiet - 7cfce436333f185333c64dcabb2529e40f1c9f50.

Все 447 SHA достижимы из официального upstream. HEAD CM включает официальный PR [#7193](https://github.com/space-wizards/RobustToolbox/pull/7193). У CM/master собственных SHA сверх официальной ветки нет.

PVS-патч [#12](https://github.com/cmss13-devs/RobustToolbox/pull/12) попал в cmu-295.0.2. Исходный d4f45b42bfb16c8bea0f290bb6f33f0185023790 и merge 501696bbdd39754b2979bab8eb7135ca81c998b1 по git merge-base --is-ancestor вернули 1 для cm/master. В этом дереве отсутствуют CMUTrySharedState, _cmuEntityStates и CMUPrepare. Чужой микротест не измеряет Open Space.

[Реестр](ledger.jsonl) покрывает все 447 SHA диапазона quiet-base..master, включая merge. Порядок и количество сверены с git rev-list. already-present = 447. Раздел summary_of_diff содержит numstat относительно первого родителя для merge. Значение already-present на официальном SHA обозначает присутствие в истории указанного target_sha. Фактическое сохранение индивидуальных изменений после последующих правок и интеграции остаётся непроверенным, кроме отдельно разобранного replay для Quiet и Starlight. Поле null означает непроверенное значение.

Лицензионное правило для кода различает работы до и после 13 марта 2019 г. и допускает явные исключения. Для ассетов действуют отдельные условия. Переносов от имени этой проверки нет. Перед переносом требуется проверить конкретные фрагменты, историю, notices и состав пакета. [Правила репозитория](https://github.com/cmss13-devs/RobustToolbox/blob/1e713f17ebf0aff5bd86886c4de3ccf771e2a577/legal.md)
