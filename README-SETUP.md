# RemoteSupport — автоматическая сборка установщиков

Комплект рассчитан на структуру исходного архива RemoteSupport:
- `RemoteSupport.Client/RemoteSupport.Client.csproj`
- `RemoteSupport.Admin/RemoteSupport.Admin.csproj`
- `RemoteSupport.Shared/RemoteSupport.Shared.csproj`

## Установка в репозиторий

Скопируйте в корень репозитория:
- `.github/workflows/build.yml`
- `installer/Client.iss`
- `installer/Admin.iss`

Структура должна выглядеть так:

```text
RemoteSupport/
├── .github/
│   └── workflows/
│       └── build.yml
├── installer/
│   ├── Client.iss
│   └── Admin.iss
├── RemoteSupport.Client/
├── RemoteSupport.Admin/
├── RemoteSupport.Shared/
└── RemoteSupport.sln
```

## Важное исправление перед первой сборкой

В `RemoteSupport.Client/RemoteSupport.Client.csproj` удалите строку:

```xml
<ApplicationIcon>app.ico</ApplicationIcon>
```

В исходном ZIP файла `app.ico` нет, а проект ссылается на него.

## Запуск сборки

1. Откройте вкладку Actions в GitHub.
2. Выберите `Build RemoteSupport installers`.
3. Нажмите `Run workflow`, выберите `main`, затем подтвердите запуск.
4. После успешного завершения откройте запуск и найдите раздел Artifacts.
5. Скачайте `RemoteSupport-Installers-Windows-x64`.

В архиве будут:
- `RemoteSupport-Client-Setup.exe`
- `RemoteSupport-Admin-Setup.exe`

## Публикация постоянного релиза

После успешной сборки создайте и отправьте тег, например `v1.0.0`:

```bash
git tag v1.0.0
git push origin v1.0.0
```

GitHub Actions соберёт установщики и прикрепит их к GitHub Release.

## Примечания

- Сборка рассчитана на Windows x64.
- Приложения публикуются self-contained: .NET Runtime включается в публикацию.
- Установщики требуют права администратора для установки в Program Files.
- Установщик не настраивает автозапуск, службу Windows, правила брандмауэра или AD.
- Перед реальным корпоративным использованием необходимо заменить заглушку `DomainAuthorizer.IsMemberOfAllowedGroup` реальной аутентификацией и авторизацией. Не развёртывайте текущую сборку в рабочей сети как защищённое средство удалённого доступа.
- Для распространения вне тестовой среды рекомендуется подписывать EXE-файлы доверенным код-подписывающим сертификатом.
