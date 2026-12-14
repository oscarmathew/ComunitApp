# ADR 0035 · Devolucions bancàries i rebuts impagats

## Context

Una devolució bancària és un càrrec real posterior a un ingrés. Desfer una
assignació de l’ADR 0033 corregeix un error intern i torna a deixar diners
disponibles. Fer-ho en una devolució permetria reutilitzar diners retornats.

## Decisió

L’administrador revisa un càrrec pendent i vàlid de l’extracte. Selecciona
una assignació vigent del mateix compte, amb import exacte en EUR i data
de cobrament anterior o igual a la del càrrec. Se sol·licita el motiu i, si
hi ha moviments coincidents, una confirmació addicional. La devolució pot
afectar una assignació d’un ingrés agrupat o un cobrament parcial.

L’ingrés continua consumit. El saldo del rebut torna a incloure només
l’import retornat. El càrrec queda conciliat i no pot convertir-se també
en despesa. Una nova assignació amb un altre ingrés permet recobrar el deute.

Si el banc ha cobrat una comissió separada, primer se’n registra o vincula la
despesa a la fila corresponent. A la confirmació es pot seleccionar aquesta
despesa del mateix compte. No es duplica ni es repercuteix automàticament a
la finca. Una despesa només es pot vincular a una devolució vigent.

Les operacions comparteixen el bloqueig financer de comunitat. Hi ha claus
foranes compostes, índexs únics de vincles actius, motiu, actor i instant.
Només es permet anul·lar amb motiu i sense sobrepassar el saldo que resta per
cobrar ni canviar la versió del pagador. La despesa de comissió es conserva.

## Consulta

Economia → Banc → Impagats mostra els rebuts amb saldo positiu que tenen
una devolució vigent o un venciment anterior a la data civil de la comunitat.
S’hi distingeixen les dues condicions. La llista és operativa i no determina
la situació jurídica del titular.

## Consulta i exportació d’impagats

La cerca per finca o pagador retorna el nombre de rebuts, el saldo pendent
total en EUR i la data civil de la comunitat. El total inclou totes les pàgines.
El servidor calcula la suma decimal i llegeix les files sota la mateixa
instantània de PostgreSQL (Repeatable Read). Un rebut vençut i retornat
compta una vegada i conserva els dos indicadors.

L’exportació torna a consultar el saldo vigent amb el filtre aplicat i els
mateixos permisos d’administració. Pot reflectir cobraments posteriors a la
consulta en pantalla. El CSV inclou finca, pagador i dades del rebut. S’evita
la memòria cau HTTP i es protegeixen els textos davant fórmules de full de
càlcul. Si hi ha més de 5.000 resultats cal acotar la cerca. No es lliuren
fitxers parcials.

## Límits

Queden pendents els càrrecs que agrupen diverses devolucions, els que
inclouen la comissió en el mateix import i els retorns inferiors a una
assignació individual. No s’infereixen imports ni es presenten fitxers SEPA.
