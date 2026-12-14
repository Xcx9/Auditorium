# Соответствие UML и реализации

Диаграммы сверены с [ТЗ от 14 декабря 2026 года](../SmartCampus_ТЗ_2026-12-14.docx) и рабочим веб-приложением. Актуальные схемы 00–02 находятся в [diagrams](../UML_lab2/ЛР2_SmartCampus/diagrams/) и [images](../UML_lab2/ЛР2_SmartCampus/images/). Отчёт ЛР 2 содержит актуальные изображения и отдельно описывает учебный пример. Особенности публичных методов описаны в [контрактах backend](backend-contracts.md).

## Карта всех диаграмм

| Диаграмма | Реализация и состояние | Задачи |
| --- | --- | --- |
| [00 — use-case системы](../UML_lab2/ЛР2_SmartCampus/diagrams/00_usecase_complete.puml) | HomeController и AccountController предоставляют каталог, карточку, отметки и учётную запись. Program запускает ручной импорт | #33–#40, #49 |
| [01 — действия пользователя](../UML_lab2/ЛР2_SmartCampus/diagrams/01_usecase_user.puml) | Гость открывает каталог и карточку. Для создания и снятия отметок требуется вход. Каталог показывает три статуса и поддерживает совместные фильтры | #35, #38, #39, #44 |
| [02 — фоновые действия](../UML_lab2/ЛР2_SmartCampus/diagrams/02_usecase_background.puml) | ScheduleBackgroundService при запуске и затем каждый час обновляет расписание, а сроки снятия отметок проверяет при запуске и каждые 30 секунд | #37, #43 |
| [03 — доменные классы](../UML_lab2/ЛР2_SmartCampus/diagrams/03_class_domain.puml) | [Entities](../../Auditorium.Core/Entities/) содержат User, Room, Lesson, OccupancyMark, ScheduleSnapshot. [AppDbContext](../../Auditorium.Infrastructure/Data/AppDbContext.cs) задаёт связи и ограничения | #33, #34 |
| [04 — сервисы](../UML_lab2/ЛР2_SmartCampus/diagrams/04_class_services.puml) | [CampusService](../../Auditorium.Core/Services/CampusService.cs), [AuthService](../../Auditorium.Core/Services/AuthService.cs), [ScheduleUpdater](../../Auditorium.Core/Services/ScheduleUpdater.cs), [IScheduleParser](../../Auditorium.Core/Interfaces/IScheduleParser.cs), [IClock](../../Auditorium.Core/Interfaces/IClock.cs). Интерфейсы хранения — Core, адаптеры — Infrastructure | #32, #35–#38, #48 |
| [05 — пользовательский процесс](../UML_lab2/ЛР2_SmartCampus/diagrams/05_activity_user.puml) | Гость просматривает каталог и карточку. После входа ставит отметку в карточке и снимает её из каталога | #35, #38, #39, #44, #45 |
| [06 — создание отметки](../UML_lab2/ЛР2_SmartCampus/diagrams/06_activity_create.puml) | CreateMark проверяет покрытие и занятость, назначает AutoReleaseAt и сохраняет отметку внутри одной транзакции CampusStore | #35, #40 |
| [07 — обновление](../UML_lab2/ЛР2_SmartCampus/diagrams/07_activity_sync.puml) | Парсер принимает только проверенного кандидата. ScheduleSnapshotStore сохраняет его транзакционно и фиксирует сбой без очистки копии | #36, #37 |
| [08 — регистрация и вход](../UML_lab2/ЛР2_SmartCampus/diagrams/08_sequence_auth.puml) | AccountController создаёт сессию после успешной регистрации или входа. AuthService проверяет учётные данные | #38, #44 |
| [09 — поиск и карточка](../UML_lab2/ЛР2_SmartCampus/diagrams/09_sequence_search.puml) | HomeController читает снимок SQLite, применяет фильтры в каталоге и выводит расписание на сегодня в карточке | #35, #39 |
| [10 — создание и конфликт](../UML_lab2/ЛР2_SmartCampus/diagrams/10_sequence_create.puml) | Частичные уникальные индексы UserId/RoomId защищают активные отметки. ConcurrentConflict возвращается при конфликте вставки. Оба конкурентных сценария покрыты тестами | #34, #35, #40 |
| [11 — своя отметка и снятие](../UML_lab2/ЛР2_SmartCampus/diagrams/11_sequence_cancel.puml) | В каталоге Web показывает собственную активную отметку. CancelMark(userId, markId) закрывает запись условным UPDATE после проверки автора | #35, #40 |
| [12 — автоснятие](../UML_lab2/ЛР2_SmartCampus/diagrams/12_sequence_auto.puml) | ReleaseDueMarks закрывает наступившие отметки временем AutoReleaseAt. Пересчёт срока при импорте выполняет ScheduleSnapshotStore. Занятие продолжает делать аудиторию занятой | #35, #37, #40, #43 |
| [13 — загрузка и резервная копия](../UML_lab2/ЛР2_SmartCampus/diagrams/13_sequence_sync.puml) | ScheduleParser, ScheduleUpdater и ScheduleSnapshotStore реализуют валидацию, постоянную копию, ошибку обновления и пересчёт срока. Фоновый запуск — Web | #36, #37, #43 |
| [14 — Person](../UML_lab2/ЛР2_SmartCampus/diagrams/14_example_person.puml) | Учебный пример в example/. Отдельный проект, вне Auditorium.slnx | #41 |

## Соответствие приложению и учебному примеру

Веб-приложение Auditorium рассчитано на гостевой просмотр каталога и карточки. После регистрации или входа пользователь получает cookie-сессию. Своя активная отметка отображается в каталоге. В каталоге доступны поиск по номеру, фильтры по корпусу, этажу и статусу, общее количество результатов и время последнего успешного импорта.

Статусы «Свободна», «Занята» и «Нет данных» вычисляются при чтении. Room.Status возвращает Free, Busy или null. Каталог и карточка используют согласованный снимок SQLite. Создание отметки выполняется в транзакции записи с ограничениями на активные UserId и RoomId. При импорте пересчитываются сроки AutoReleaseAt. Фоновый обработчик и веб-запросы закрывают отметки по уже сохранённым срокам.

[Auditorium.slnx](../../Auditorium.slnx) объединяет Core, Infrastructure, Web и Tests. Учебные проекты app и example из ЛР 2 запускаются отдельно. В app генератор строит свойство Status, которое заполняется учебным сервисом. В веб-версии производное значение вычисляет метод Room.Status. Диаграмма 14 описывает отдельный пример Person.

Для приёмки действуют критерии раздела 8 актуального ТЗ. Тесты парсера используют контрольные ответы, а приёмка включает получение расписания от МИЭТ.
