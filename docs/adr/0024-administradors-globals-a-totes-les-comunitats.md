# ADR 0024 — Els administradors globals administren totes les comunitats

## Estat
Acceptat. Substitueix les restriccions "l'administració global per si sola no
concedeix accés" dels ADR 0002, 0007, 0009, 0010, 0011, 0013, 0014, 0016, 0017,
0018, 0020 i 0022.

## Context
Una comunitat acabada de crear no té cap persona ni pertinença. Com que gairebé
totes les operacions exigien administració local, un administrador global no
podia donar d'alta persones ni configurar la comunitat sense crear una persona
fictícia. Decisió confirmada per l'usuari: els administradors globals actuen de
facto com a administradors de totes les comunitats i no necessiten cap persona
en aquella comunitat.

## Decisió
- Un compte amb el rol Identity `GlobalAdministrator` té els mateixos permisos
  d'administració que un administrador local a qualsevol comunitat: persones,
  finques, titularitats i rectificacions, coeficients i polítiques, junta,
  usuaris i invitacions, categories i despeses, comptes bancaris, extractes,
  perfils d'importació i dades generals.
- No es crea cap `Person` ni `CommunityMembership` sintètica per a l'actor global.
  Els llistats d'usuaris i administradors de la comunitat mostren només
  pertinences locals reals.
- La regla de l'últim administrador local compta només pertinences locals
  habilitades; el rol global no la substitueix.
- Nomenar o retirar administradors locals continua reservat als globals (ADR 0021).
- L'autorització es centralitza a la funció PostgreSQL
  `comunitapp_can_administer(community uuid, actor uuid)`, mapejada a EF Core com
  `CommunityDbContext.CanAdminister`. Retorna cert si la comunitat existeix i
  l'actor té una pertinença local habilitada d'administrador o el rol global.
  Les consultes LINQ i les escriptures SQL atòmiques la fan servir, de manera que
  la comprovació es manté dins de la mateixa sentència.
- Les capacitats de comunitat (`canInvite`) reflecteixen aquest permís, i la
  interfície mostra Persones, Despeses, Usuaris i Configuració als globals.

## Conseqüències
- Els membres ordinaris i els administradors d'altres comunitats continuen sense
  accés; l'aïllament per `CommunityId` es manté.
- Retirar el rol global retira immediatament l'accés a les comunitats on no hi
  ha pertinença local.
- La migració `GlobalAdministratorsAdministerAllCommunities` crea la funció; el
  `Down` l'elimina.

## Verificació
Les proves HTTP i de repositori sobre PostgreSQL comproven que un global sense
pertinença ni persona obté accés a junta, usuaris, titularitats, rectificacions,
categories, coeficients i invitacions.
