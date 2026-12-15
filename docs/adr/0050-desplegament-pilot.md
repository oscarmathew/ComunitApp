# ADR 0050 · Desplegament del pilot

**Proposta pendent de confirmació.** No autoritza contractacions, canvis de DNS ni ús de dades reals.

## Elecció proposada

Començar amb un únic VPS de Hetzner a Alemanya per a proves amb dades fictícies.
Fer servir Ubuntu Server 24.04 LTS, Docker Compose i Coolify autoallotjat.
Prendre com a referència 4 vCPU x86, 8 GB de RAM i 80 GB de disc.
Mesurar el consum durant les importacions, els desplegaments i les còpies abans de dimensionar producció.

## Cost i dedicació

| Opció | Preu de referència | Manteniment mensual estimat |
|---|---|---|
| [Hetzner](https://www.hetzner.com/cloud/cost-optimized/) | CX33 des de 8,99 €/mes sense IVA, subjecte a disponibilitat | 1–2 h per actualitzar el sistema i Coolify, revisar alertes i verificar còpies |
| [Railway](https://docs.railway.com/pricing/plans) | Pro des de 20 USD/mes amb consum inclòs fins a aquest import i excedent segons ús | 0,5–1 h per revisar consum, alertes i còpies |

Són estimacions de planificació sense instal·lació inicial ni incidències. Cal pressupostar també domini, IP, còpies externes, trànsit addicional i impostos. Els preus de partida cobreixen recursos diferents. El CX33 figurava sense disponibilitat en consultar el catàleg. Cal validar oferta i cost total abans de contractar.

Prioritzem la portabilitat de Compose i un cost de servidor previsible. Un únic VPS concentra les avaries i requereix manteniment propi. Revisarem Railway si les hores reals de manteniment superen l’estalvi. [Coolify](https://coolify.io/docs/get-started/installation) també consumeix recursos del servidor.

## Circuit proposat

1. Després de superar la CI de GitHub Actions a main, construir les imatges una vegada i publicar-les a GHCR. Identificar cada versió pels digests de les imatges i la migració corresponent.
2. Desplegar automàticament a `staging.<domini>`. Restringir l’accés a proves i al panell de Coolify. El proxy de Coolify gestiona tot el TLS públic. Caddy serveix Angular internament i deriva `/api` a ASP.NET Core sota el mateix origen. PostgreSQL 17 té volum persistent i cap port públic.
3. Executar les migracions amb credencials separades. Verificar salut, inici de sessió i accés a una comunitat fictícia. Aturar la promoció si falla una prova. Assajar la reversió amb una versió compatible amb l’esquema migrat.
4. A la fase 5, preparar `app.<domini>` en un servidor separat amb secrets, claus i dades independents. Promoure els mateixos digests amb aprovació manual. Exigir còpies externes xifrades, restauració provada, monitoratge, MFA, revisió RGPD i autorització abans d’importar dades reals.

El domini ha d’estar sota control del projecte. Cal confirmar-ne la titularitat abans de configurar els subdominis.
