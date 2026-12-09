# ADR 0020 · Consulta de despeses per període i exportació

Estat: implementat. 8 de desembre de 2026.

## Abast

Consulta de les despeses registrades de la comunitat, amb dates civils inicial
i final opcionals i inclusives, cerca literal de concepte, ordenació i
paginació. Sense dates es consulta tot el registre. Manté el comportament de
cerca existent, sensible a majúscules. No modifica el registre ni les decisions
d'extractes, ni incorpora criteris de pagament, saldo o repartiment.

El total és la suma dels imports registrats del conjunt filtrat complet, no
només de la pàgina visible. El nombre de registres també és global al filtre.
L'alta de despeses i la consulta individual existents es conserven.

## Arquitectura i exactitud

`ExpenseReportService : BaseLogic`, DTOs i ports `IExpenseReportReader` i
`IExpenseCsvWriter` a Application. FluentValidation comprova dates, ordre de
període, cerca i PageQuery. Identitat i política d'accés injectades. No cal
TimeProvider perquè no es dedueix cap període de la data actual.

`ExpenseReportReader : BaseRepository<Expense>` implementa lectura a
Infrastructure, amb filtres/ordre compartits per consulta i exportació.
Autorització local i CommunityId a totes les consultes; un rol global per si
sol no dona accés. Revalidació al repositori i denegació per defecte.

Cada lectura usa RepeatableRead: total, nombre, categoria i pàgina corresponen
a la mateixa instantània. El total es calcula com SUM(numeric) a PostgreSQL i
es converteix a text al SQL abans de materialitzar-se. Això evita overflow o
arrodoniment quan la suma supera decimal de .NET. API i Angular transporten i
mostren imports com a cadenes exactes, sense Number/float/double. Sense
resultats: 0 registres i 0.00 EUR. No hi ha migració ni dependències noves.

## Exportació CSV

Exporta totes les files dels mateixos filtres i ordre, independentment de la
pàgina. Màxim 5.000 despeses per petició; es llegeix una fila addicional per
detectar excés. En superar el límit es retorna error i no es genera cap fitxer
parcial. Cal reduir el període o la cerca. No s'exporten altres comunitats.

`ExpenseCsvWriter` d'Infrastructure genera UTF-8 amb BOM, punt i coma, CRLF,
camps entre cometes i escapament de cometes i salts interns. Capçalera inicial
en català: Data, Concepte, Categoria, Import, Moneda, Origen, Identificador i
Registrada (UTC). Data ISO, import amb dos decimals i coma, EUR i auditoria UTC.
Concepte i categoria que comencen amb caràcters de fórmula (= + - @), també
precedits d'espais/control/BOM, porten apòstrof de protecció per a fulls de càlcul.
La representació d'exportació no modifica els textos originals al registre.

GET /api/communities/{community}/expense-report i /expense-report/export,
amb autorització i validació al servidor. Respostes no-store; CSV com a
attachment amb nom fix i nosniff. Són operacions de lectura sense efectes de
negoci. No s'envien fitxers a tercers ni s'afegeixen tasques en segon pla.

## UI i navegació

Pestanya Resum a Despeses, component separat carregat amb defer. Dates i cerca
amb aplicació expressa, total i recompte del filtre, taula oficial ZardUI en
totes les amplades, ordenació remota, densitat i paginació compartides. Opcions
al darrer th, actualització amb icona al peu i exportació amb icona/nom accessible.
Els filtres pendents d'aplicar desactiven l'exportació per evitar discrepàncies.

La vista es conserva en memòria en consultar una despesa i tornar-hi; recupera
les dades autoritzades amb els filtres i pàgina anteriors. Enrere/endavant
natius mantenen la vista. Una recàrrega completa recupera la ruta Resum i
restableix els filtres; aquests no es desen a URL, history.state o localStorage.
Canviar de comunitat neteja filtres, totals i respostes pendents. Sortir de la
vista invalida lectures i descàrregues pendents; no es lliuren fitxers d'un
context anterior. El Blob de descàrrega té URL temporal revocada.

## Evidència i pendents

Proves unitàries de validació/permisos i límit sense exportació parcial.
PostgreSQL real amb dates límit, cerca, paginació, aïllament i suma de mil
imports màxims superior a decimal de .NET. HTTP real amb consulta, exportació,
capçaleres i denegació a membres/altres comunitats. CSV amb injecció de fórmula,
cometes, salts i imports exactes. Angular amb dates invàlides, total independent
de pàgina, filtre aplicat/exportació i context. Navegador en mòbil/escriptori,
descàrrega llegida com a CSV i retorn de detall sense perdre els filtres.

El tauler econòmic global, agrupacions per categoria, pressupost, ingressos,
rectificacions, rebuts i conciliació continuen pendents. Aquest resum només
consulta les despeses ja registrades.

> Nota: les restriccions sobre administradors globals d'aquest ADR queden substituïdes per l'ADR 0024; els globals administren totes les comunitats sense pertinença ni persona.
