# ADR 0027 · Simulació de derrames extraordinàries

La simulació és una consulta de l’administració d’una comunitat. Utilitza la regla de repartiment actual per calcular l’import total per finca segons l’ADR 0025. El calendari recull les dates civils i els imports explícits dels venciments per al conjunt de la comunitat. Els imports s’expressen en EUR i la suma ha de quadrar al cèntim amb el total. La resposta presenta els venciments ordenats per data.

La simulació és temporal. La consolidació haurà de conservar l’acord, els participants i els imports aprovats. El tractament de les finques amb diversos cotitulars queda pendent de definició.

## Rebut del mes d’un canvi de titularitat

Criteri acordat per a la futura emissió de rebuts. En registrar un canvi de titularitat, l’administrador tria si paga el titular sortint o l’entrant per al venciment seleccionat del mes del canvi. Abans de confirmar, veu el venciment, l’import íntegre i el nom del pagador. La comunitat emet un únic rebut. Qualsevol compensació entre les parts és privada i es gestiona fora de ComunitAPP.

Els venciments posteriors corresponen a la nova titularitat. Un rebut ja emès requereix una rectificació explícita per canviar-ne el pagador.

## Registre i rectificació des de la finca

L’administrador registra la referència de l’acord i del venciment, la data i l’import íntegre aprovat per a la finca. La clau de duplicat combina comunitat, finca, referència i data. En aquesta primera versió l’import s’introdueix manualment. La simulació continua sent independent.

El final de titularitat és inclusiu. En un relleu entre dues persones, el període entrant comença l’endemà de l’últim dia del sortint. El servidor comprova les titularitats vigents abans de registrar l’emissió. Els casos de cotitularitat ambigua o de múltiples relleus al mateix mes requereixen definir el criteri d’imputació. Cada rectificació del pagador incorpora motiu, autor, instant i versió, i conserva l’import, la referència i la data originals.

## Registre dels acords

La simulació esdevé un acord persistent quan l’administrador confirma la referència de l’acta, la data de la reunió i el concepte. En confirmar, el servidor torna a calcular el repartiment i compara amb la simulació revisada la versió i el nom de la regla, les finques, els pesos, les exclusions, els imports i el calendari. Un canvi obliga a revisar el nou càlcul.

La consulta d’un acord llegeix la instantània immutable registrada amb l’autor i l’instant de confirmació. La comunitat pot registrar més d’una derrama aprovada en una mateixa reunió. La clau de petició evita duplicar una confirmació reenviada. L’emissió posterior dels rebuts continua sent una operació explícita.

## Generació dels venciments per finca

Des del detall d’un acord, l’administrador pot generar una vegada el calendari individual. El càlcul parteix exclusivament dels totals per finca i dels venciments globals de la instantània aprovada. Segueix la data civil de venciment i, en cas d’empat, l’ordre registrat. Cada venciment es reparteix en proporció al saldo pendent de cada finca aplicant el mètode dels residus més grans i els desempats de l’ADR 0025. A continuació es dedueix la quota assignada de cada saldo. Al darrer venciment, el repartiment coincideix amb els saldos pendents. S’hi conserven els imports zero per poder verificar el desglossament complet.

L’operació atòmica conserva l’autor, l’instant UTC, el número de venciment i els imports EUR per finca. Una petició repetida recupera el mateix pla. Els acords anteriors a la funcionalitat segueixen el mateix procediment. Els rebuts i els cobraments tenen el seu propi cicle.

## Emissió des del calendari individual

La clau d’origen és la comunitat, l’acord, el número de venciment i la finca. En emetre, el client només indica la titularitat seleccionada. El servidor llegeix la referència, la data i l’import del calendari immutable i torna a comprovar les titularitats elegibles. L’emissió requereix un import positiu i una confirmació explícita. Una restricció única impedeix dues emissions del mateix origen.

L’enllaç es conserva a la primera versió del rebut. La consulta del calendari mostra el pagador de la versió més recent, incloses les rectificacions fetes a la finca. Els rebuts manuals previs mantenen l’historial. Una coincidència de finca, referència i data entre els dos circuits impedeix l’emissió duplicada. Les referències manuals diferents s’han de revisar a l’historial de la finca.
