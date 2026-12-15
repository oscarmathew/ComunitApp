# ADR 0019 · Importació assistida d'Excel

Estat: implementat. 8 de desembre de 2026.

## Abast i arquitectura

Excel `.xlsx` comparteix el flux de preparació i revisió dels ADR 0016/0017.
Inspeccionar un llibre només retorna els fulls de càlcul visibles. L'operador
tria explícitament un full i confirma EUR abans de preparar-lo. La inspecció
no desa fitxers, lots, files ni despeses. La càrrega només crea propostes pendents.

Application defineix `IWorkbookStatementParser` i DTOs de fulls, mantenint la
sortida normalitzada `StatementPreview` existent. `StatementImportService`
autoritza el compte abans de llegir, fixa escala 2 i comparteix persistència,
comprovació EUR i regles de revisió amb CSV. Cap dependència d'Infrastructure
al controlador; adaptació HTTP amb CSRF i límits de multipart.

`XlsxBankStatementParser` és un adaptador de lectura OOXML acotat a Infrastructure.
Utilitza ZipArchive i XmlReader de .NET 10, sense paquets nous ni motor de càlcul.
No és una implementació general d'Excel: no modifica llibres ni interpreta
format visual, estils, gràfics, macros o fórmules. El suport a text inline,
shared strings/rich text, cel·les numèriques, dates i fulls és explícit i provat.
Els fulls de gràfics i ocults no s'ofereixen com a extractes.

CSV i XLSX comparteixen `StatementRowNormalizer`: mapping, validació de dates,
imports exactes, càrrec/abonament, errors per fila i límits funcionals. Els tests
CSV existents preserven el contracte previ, inclòs el hash de mapping.

## Valors i dates

- Cel·les de text: format de data i separador decimal triats per l'operador;
  decimals sobrants rebutjats, sense arrodoniment.
- Cel·les numèriques: text invariant OOXML, inclosa notació científica, expandit
  exactament amb operacions de cadenes. No s'utilitza double/float. S'eliminen
  zeros finals que només formen part de la representació numèrica; un valor
  real amb més de dos decimals continua sent invàlid. No es corregeixen residus
  binaris exportats com `12.300000000000001`.
- Dates numèriques: sistema 1900 o 1904 declarat al llibre. Només s'accepten dies
  enters, sense fracció horària. El dia fictici 29/02/1900 (serial 60) és invàlid.
  Cel·les ISO de tipus data admeten `yyyy-MM-dd`; no es converteixen timestamps
  ni zones horàries implícitament. Dates de negoci amb DateOnly.
- Identificadors numèrics es llegeixen amb el valor emmagatzemat; no es reconstrueix
  el format visual de zeros inicials. Les referències textuals es preserven.
- Fórmules en columnes seleccionades: error de fila, amb valor calculat en memòria
  cau ignorat. Errors de cel·la, tipus no admesos i índexs shared-string invàlids
  també bloquegen la incorporació de la fila. No hi ha recàlcul ni execució.

Les cel·les absents equivalen a buides; no cal que totes les files continguin
el mateix nombre de cel·les XML. Es preserva el número de fila real del full.
Files buides s'ometen; HasHeader decideix si la primera fila no buida és capçalera.
No hi ha detecció silenciosa de taules ni salt automàtic de títols del banc;
l'ADR 0043 hi afegeix una proposta explícita i editable (inclosa `SkipRows`) que
mai importa res per si sola.

## Límits i contingut admès

Màxim 2 MiB de fitxer i 10.000 files de dades, 100 columnes, 4.000 caràcters per
camp. ZIP amb fins a 256 entrades i 32 MiB descomprimits, fins a 16 MiB per part;
el pressupost també es comprova sobre bytes realment llegits. Metadades XML
limitades a 256 Ki caràcters, fins a 20 fulls, 250.000 cel·les, 100.000 shared
strings i 20.002 elements de fila (incloses buides). Lectures cancel·lables.

No es descomprimeix al sistema de fitxers. Camins normalitzats dins del paquet,
entrades duplicades/ambigües rebutjades i relacions validades. DTD prohibit,
XmlResolver nul i cap resolució externa. Enllaços externs, macros/ActiveX/objetes
incrustats, llibres xifrats i paquets no admesos es rebutgen. XLS antic i XLSM
no s'accepten. La terminació del nom no substitueix la validació del contingut.

## Identitat de la importació i permisos

Hash SHA-256 dels bytes originals i hash de mapping amb prefix `xlsx-v1|EUR|2`,
full seleccionat i columnes/opcions rellevants. El separador CSV es canonitza
perquè no s'utilitza en Excel. Mateix compte, bytes, full i mapping reutilitzen
el lot; canviar de full genera un lot diferent. CSV manté el prefix preexistent.
Una exportació nova continua requerint revisió de possibles coincidències.

Permisos locals, FK compostes, transaccions, autorització final al SQL i
confirmació expressa de Create/Link/Ignore es mantenen. No s'introdueixen
pagaments, saldos ni conciliació. Sense migració de dades ni canvis de permisos.

## UI i perfils

Controls ZardUI existents, sense dependències noves. El fitxer queda en memòria
del navegador; la llista de fulls es llegeix amb el compte autoritzat. Substituir
fitxer, canviar compte/comunitat o sortir de la vista invalida respostes antigues.
El full no es tria automàticament i canviar-lo desmarca la confirmació EUR.

Els perfils de columnes de l'ADR 0018 es poden aplicar a Excel: comparteixen les
columnes i opcions de text; el separador CSV no s'hi utilitza. El full és una
tria del fitxer actual i no es desa al perfil. El contracte immutable de perfils
versió 1 es preserva. Recarregar la pàgina no recupera fitxers del navegador;
un lot ja preparat sí que es rellegeix amb autorització.

## Verificació

Proves de normalització comuna, precisió, notació científica, sistemes de data,
files físiques, cel·les disperses, shared strings, fórmules i errors. Paquets
malformats, DTD, relacions externes, camins, duplicats i límits rebutjats.
HTTP/PostgreSQL reals per a CSRF, aïllament, inspecció sense escriptures,
selecció de full, reimportació i confirmació expressa. Angular cobreix tria
obligatòria, confirmació EUR i descarte de metadades d'un fitxer anterior.
Recorregut de navegador amb un llibre fictici generat per openpyxl, també en mòbil.
