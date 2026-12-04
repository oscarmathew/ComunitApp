# ADR 0001 · Fonaments de ComunitAPP

El monòlit modular publica una API ASP.NET Core. Domain és el nucli, Application depèn de Domain, Infrastructure implementa la persistència amb EF Core i Npgsql, i Api compon els serveis. PostgreSQL 17 s'executa amb Compose i només publica el port a la interfície loopback en desenvolupament.

L'API exposa `/health` per comprovar el procés i `/health/ready` per comprovar la connexió amb PostgreSQL. OpenAPI s'exposa només en desenvolupament. La referència directa a Microsoft.OpenApi 2.13.1 força una versió corregida de la dependència transitiva dins de la sèrie 2.x.

El client és Angular 21 estable amb components standalone, Signals, Reactive Forms i Tailwind CSS 4. Incorporem el botó de [ZardUI](https://zardui.com/r/button.json) com a codi font amb la llicència MIT i resolem les icones amb ng-icons 33, compatible amb Angular 21. El selector provisional usa un control natiu amb etiqueta accessible. L'idioma font és el català i els missatges són extraïbles amb Angular i18n.

El context EF encara no té entitats ni migracions. ASP.NET Core Identity i els permisos per comunitat corresponen a la fase 1. FluentValidation s'incorporarà quan hi hagi entrades de l'API per validar. Les regles del pilot es tractaran com a configuració de la comunitat quan existeixi el model corresponent.
