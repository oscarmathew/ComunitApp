<#
.SYNOPSIS
  Seeds a fictitious pilot community (8 properties, fictitious neighbours and ownerships) through the public API.

.DESCRIPTION
  Uses the normal HTTP API so that validation, authorization and audit rules apply exactly as in the UI.
  Requires a running API and a global administrator account. Idempotent: if a community with the same
  name already exists the script stops without changes. All personal data is fictitious (example.test).
  Never run against a database containing real data.
  This is a create-once helper, not a transactional or resumable import. An interrupted run may leave
  a partial community. An existing name is always skipped without validation or repair; inspect the
  partial data manually or choose a new fictitious CommunityName. No accounts or memberships are created.

.EXAMPLE
  ./scripts/seed-pilot.ps1 -Email admin@example.test -Password 'secret'
#>
param(
	[Parameter(Mandatory)] [string] $Email,
	[Parameter(Mandatory)] [string] $Password,
	[string] $BaseUrl = 'https://localhost:5011',
	[string] $CommunityName = 'Comunitat pilot (fictícia)',
	[string] $TimeZone = 'Europe/Madrid'
)
$ErrorActionPreference = 'Stop'
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

function Invoke-Api([string] $Method, [string] $Path, $Body = $null) {
	$headers = @{}
	if ($Method -ne 'GET') {
		$csrf = Invoke-RestMethod -Uri "$BaseUrl/api/session/csrf" -WebSession $session
		$headers['X-CSRF-TOKEN'] = $csrf.token
	}
	$params = @{ Uri = "$BaseUrl$Path"; Method = $Method; WebSession = $session; Headers = $headers; ContentType = 'application/json; charset=utf-8' }
	if ($null -ne $Body) { $params.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 5)) }
	try { Invoke-RestMethod @params }
	catch { throw "$Method $Path failed: $(<#
.SYNOPSIS
  Seeds a fictitious pilot community (8 properties, fictitious neighbours and ownerships) through the public API.

.DESCRIPTION
  Uses the normal HTTP API so that validation, authorization and audit rules apply exactly as in the UI.
  Requires a running API and a global administrator account. Idempotent: if a community with the same
  name already exists the script stops without changes. All personal data is fictitious (example.test).
  Never run against a database containing real data.

.EXAMPLE
  ./scripts/seed-pilot.ps1 -Email admin@example.test -Password 'secret'
#>
param(
	[Parameter(Mandatory)] [string] $Email,
	[Parameter(Mandatory)] [string] $Password,
	[string] $BaseUrl = 'https://localhost:5011',
	[string] $CommunityName = 'Comunitat pilot (fictícia)',
	[string] $TimeZone = 'Europe/Madrid'
)
$ErrorActionPreference = 'Stop'
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

function Invoke-Api([string] $Method, [string] $Path, $Body = $null) {
	$headers = @{}
	if ($Method -ne 'GET') {
		$csrf = Invoke-RestMethod -Uri "$BaseUrl/api/session/csrf" -WebSession $session
		$headers['X-CSRF-TOKEN'] = $csrf.token
	}
	$params = @{ Uri = "$BaseUrl$Path"; Method = $Method; WebSession = $session; Headers = $headers; ContentType = 'application/json; charset=utf-8' }
	if ($null -ne $Body) { $params.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 5)) }
	Invoke-RestMethod @params
}

Invoke-Api POST '/api/session/login' @{ email = $Email; password = $Password } | Out-Null
Write-Host "Signed in as $Email"

$existing = @(); $page = 1
do {
    $batch = @(Invoke-Api GET "/api/session/communities?page=$page&pageSize=50")
    $existing += $batch | Where-Object { $_.name -eq $CommunityName }
    $page++
} while ($batch.Count -eq 50 -and -not $existing)
if ($existing) { Write-Host "Community '$CommunityName' already exists ($($existing[0].id)). Nothing to do."; return }

$community = Invoke-Api POST '/api/communities' @{ name = $CommunityName; timeZoneId = $TimeZone }
$root = "/api/communities/$($community.id)"
Write-Host "Created community $($community.id)"

$properties = [ordered]@{
	'Baixos 1a' = 'Commercial'; 'Baixos 2a' = 'Commercial'
	'1r 1a' = 'Residential'; '1r 2a' = 'Residential'
	'2n 1a' = 'Residential'; '2n 2a' = 'Residential'
	'3r 1a' = 'Residential'; '3r 2a' = 'Residential'
}
$propertyIds = [ordered]@{}
foreach ($name in $properties.Keys) {
	$propertyIds[$name] = (Invoke-Api POST "$root/properties" @{ name = $name; kind = $properties[$name] }).id
}
Write-Host "Created $($propertyIds.Count) properties"

$people = [ordered]@{
	'Anna Puig Ferrer'      = 'anna.puig@example.test'
	'Jordi Vila Roca'       = 'jordi.vila@example.test'
	'Núria Soler Camps'     = $null
	'Pere Martí Bosch'      = 'pere.marti@example.test'
	'Marta Ribas Pujol'     = $null
	'Josep Font Serra'      = 'josep.font@example.test'
	'Laia Costa Mas'        = 'laia.costa@example.test'
	'Òscar Giménez Prat'    = $null
	'Èlia Torrent Vidal'    = 'elia.torrent@example.test'
	'Ferran Comas Sala'     = $null
}
$personIds = [ordered]@{}
foreach ($name in $people.Keys) {
	$personIds[$name] = (Invoke-Api POST "$root/people" @{ name = $name; email = $people[$name] }).id
}
Write-Host "Created $($personIds.Count) people"

# Current owners, including co-ownership and one person owning two units, plus one historic ownership.
$ownerships = @(
	@('Baixos 1a', 'Ferran Comas Sala', '2015-03-01', $null),
	@('Baixos 2a', 'Josep Font Serra', '2019-06-15', $null),
	@('1r 1a', 'Anna Puig Ferrer', '2010-01-10', $null),
	@('1r 1a', 'Jordi Vila Roca', '2010-01-10', $null),
	@('1r 2a', 'Núria Soler Camps', '2018-09-01', $null),
	@('2n 1a', 'Marta Ribas Pujol', '2008-02-01', '2021-04-30'),
	@('2n 1a', 'Pere Martí Bosch', '2021-05-01', $null),
	@('2n 2a', 'Laia Costa Mas', '2016-11-20', $null),
	@('3r 1a', 'Òscar Giménez Prat', '2012-07-01', $null),
	@('3r 2a', 'Èlia Torrent Vidal', '2020-01-15', $null),
	@('3r 2a', 'Josep Font Serra', '2020-01-15', $null)
)
foreach ($o in $ownerships) {
	Invoke-Api POST "$root/properties/$($propertyIds[$o[0]])/ownerships" @{ personId = $personIds[$o[1]]; validFrom = $o[2]; validTo = $o[3] } | Out-Null
}
Write-Host "Created $($ownerships.Count) ownerships"
Write-Host "Pilot community ready: $($community.id)"
.Exception.Message) $(<#
.SYNOPSIS
  Seeds a fictitious pilot community (8 properties, fictitious neighbours and ownerships) through the public API.

.DESCRIPTION
  Uses the normal HTTP API so that validation, authorization and audit rules apply exactly as in the UI.
  Requires a running API and a global administrator account. Idempotent: if a community with the same
  name already exists the script stops without changes. All personal data is fictitious (example.test).
  Never run against a database containing real data.

.EXAMPLE
  ./scripts/seed-pilot.ps1 -Email admin@example.test -Password 'secret'
#>
param(
	[Parameter(Mandatory)] [string] $Email,
	[Parameter(Mandatory)] [string] $Password,
	[string] $BaseUrl = 'https://localhost:5011',
	[string] $CommunityName = 'Comunitat pilot (fictícia)',
	[string] $TimeZone = 'Europe/Madrid'
)
$ErrorActionPreference = 'Stop'
$session = New-Object Microsoft.PowerShell.Commands.WebRequestSession

function Invoke-Api([string] $Method, [string] $Path, $Body = $null) {
	$headers = @{}
	if ($Method -ne 'GET') {
		$csrf = Invoke-RestMethod -Uri "$BaseUrl/api/session/csrf" -WebSession $session
		$headers['X-CSRF-TOKEN'] = $csrf.token
	}
	$params = @{ Uri = "$BaseUrl$Path"; Method = $Method; WebSession = $session; Headers = $headers; ContentType = 'application/json; charset=utf-8' }
	if ($null -ne $Body) { $params.Body = [Text.Encoding]::UTF8.GetBytes(($Body | ConvertTo-Json -Depth 5)) }
	Invoke-RestMethod @params
}

Invoke-Api POST '/api/session/login' @{ email = $Email; password = $Password } | Out-Null
Write-Host "Signed in as $Email"

$existing = @(); $page = 1
do {
    $batch = @(Invoke-Api GET "/api/session/communities?page=$page&pageSize=50")
    $existing += $batch | Where-Object { $_.name -eq $CommunityName }
    $page++
} while ($batch.Count -eq 50 -and -not $existing)
if ($existing) { Write-Host "Community '$CommunityName' already exists ($($existing[0].id)). Nothing to do."; return }

$community = Invoke-Api POST '/api/communities' @{ name = $CommunityName; timeZoneId = $TimeZone }
$root = "/api/communities/$($community.id)"
Write-Host "Created community $($community.id)"

$properties = [ordered]@{
	'Baixos 1a' = 'Commercial'; 'Baixos 2a' = 'Commercial'
	'1r 1a' = 'Residential'; '1r 2a' = 'Residential'
	'2n 1a' = 'Residential'; '2n 2a' = 'Residential'
	'3r 1a' = 'Residential'; '3r 2a' = 'Residential'
}
$propertyIds = [ordered]@{}
foreach ($name in $properties.Keys) {
	$propertyIds[$name] = (Invoke-Api POST "$root/properties" @{ name = $name; kind = $properties[$name] }).id
}
Write-Host "Created $($propertyIds.Count) properties"

$people = [ordered]@{
	'Anna Puig Ferrer'      = 'anna.puig@example.test'
	'Jordi Vila Roca'       = 'jordi.vila@example.test'
	'Núria Soler Camps'     = $null
	'Pere Martí Bosch'      = 'pere.marti@example.test'
	'Marta Ribas Pujol'     = $null
	'Josep Font Serra'      = 'josep.font@example.test'
	'Laia Costa Mas'        = 'laia.costa@example.test'
	'Òscar Giménez Prat'    = $null
	'Èlia Torrent Vidal'    = 'elia.torrent@example.test'
	'Ferran Comas Sala'     = $null
}
$personIds = [ordered]@{}
foreach ($name in $people.Keys) {
	$personIds[$name] = (Invoke-Api POST "$root/people" @{ name = $name; email = $people[$name] }).id
}
Write-Host "Created $($personIds.Count) people"

# Current owners, including co-ownership and one person owning two units, plus one historic ownership.
$ownerships = @(
	@('Baixos 1a', 'Ferran Comas Sala', '2015-03-01', $null),
	@('Baixos 2a', 'Josep Font Serra', '2019-06-15', $null),
	@('1r 1a', 'Anna Puig Ferrer', '2010-01-10', $null),
	@('1r 1a', 'Jordi Vila Roca', '2010-01-10', $null),
	@('1r 2a', 'Núria Soler Camps', '2018-09-01', $null),
	@('2n 1a', 'Marta Ribas Pujol', '2008-02-01', '2021-04-30'),
	@('2n 1a', 'Pere Martí Bosch', '2021-05-01', $null),
	@('2n 2a', 'Laia Costa Mas', '2016-11-20', $null),
	@('3r 1a', 'Òscar Giménez Prat', '2012-07-01', $null),
	@('3r 2a', 'Èlia Torrent Vidal', '2020-01-15', $null),
	@('3r 2a', 'Josep Font Serra', '2020-01-15', $null)
)
foreach ($o in $ownerships) {
	Invoke-Api POST "$root/properties/$($propertyIds[$o[0]])/ownerships" @{ personId = $personIds[$o[1]]; validFrom = $o[2]; validTo = $o[3] } | Out-Null
}
Write-Host "Created $($ownerships.Count) ownerships"
Write-Host "Pilot community ready: $($community.id)"
.ErrorDetails.Message)" }
}

Invoke-Api POST '/api/session/login' @{ email = $Email; password = $Password } | Out-Null
Write-Host "Signed in as $Email"

$existing = @(); $page = 1
do {
    $batch = @(Invoke-Api GET "/api/session/communities?page=$page&pageSize=50")
    $existing += $batch | Where-Object { $_.name -eq $CommunityName }
    $page++
} while ($batch.Count -eq 50 -and -not $existing)
if ($existing) { Write-Host "Community '$CommunityName' already exists ($($existing[0].id)). Nothing to do."; return }

$community = Invoke-Api POST '/api/communities' @{ name = $CommunityName; timeZoneId = $TimeZone }
$root = "/api/communities/$($community.id)"
Write-Host "Created community $($community.id)"

$properties = [ordered]@{
	'Baixos 1a' = 'Commercial'; 'Baixos 2a' = 'Commercial'
	'1r 1a' = 'Residential'; '1r 2a' = 'Residential'
	'2n 1a' = 'Residential'; '2n 2a' = 'Residential'
	'3r 1a' = 'Residential'; '3r 2a' = 'Residential'
}
$propertyIds = [ordered]@{}
foreach ($name in $properties.Keys) {
	$propertyIds[$name] = (Invoke-Api POST "$root/properties" @{ name = $name; kind = $properties[$name] }).id
}
Write-Host "Created $($propertyIds.Count) properties"

$people = [ordered]@{
	'Anna Puig Ferrer'      = 'anna.puig@example.test'
	'Jordi Vila Roca'       = 'jordi.vila@example.test'
	'Núria Soler Camps'     = $null
	'Pere Martí Bosch'      = 'pere.marti@example.test'
	'Marta Ribas Pujol'     = $null
	'Josep Font Serra'      = 'josep.font@example.test'
	'Laia Costa Mas'        = 'laia.costa@example.test'
	'Òscar Giménez Prat'    = $null
	'Èlia Torrent Vidal'    = 'elia.torrent@example.test'
	'Ferran Comas Sala'     = $null
}
$personIds = [ordered]@{}
foreach ($name in $people.Keys) {
	$personIds[$name] = (Invoke-Api POST "$root/people" @{ name = $name; email = $people[$name] }).id
}
Write-Host "Created $($personIds.Count) people"

# Current owners, including co-ownership and one person owning two units, plus one historic ownership.
$ownerships = @(
	@('Baixos 1a', 'Ferran Comas Sala', '2015-03-01', $null),
	@('Baixos 2a', 'Josep Font Serra', '2019-06-15', $null),
	@('1r 1a', 'Anna Puig Ferrer', '2010-01-10', $null),
	@('1r 1a', 'Jordi Vila Roca', '2010-01-10', $null),
	@('1r 2a', 'Núria Soler Camps', '2018-09-01', $null),
	@('2n 1a', 'Marta Ribas Pujol', '2008-02-01', '2021-04-30'),
	@('2n 1a', 'Pere Martí Bosch', '2021-05-01', $null),
	@('2n 2a', 'Laia Costa Mas', '2016-11-20', $null),
	@('3r 1a', 'Òscar Giménez Prat', '2012-07-01', $null),
	@('3r 2a', 'Èlia Torrent Vidal', '2020-01-15', $null),
	@('3r 2a', 'Josep Font Serra', '2020-01-15', $null)
)
foreach ($o in $ownerships) {
	Invoke-Api POST "$root/properties/$($propertyIds[$o[0]])/ownerships" @{ personId = $personIds[$o[1]]; validFrom = $o[2]; validTo = $o[3] } | Out-Null
}
Write-Host "Created $($ownerships.Count) ownerships"
Write-Host "Pilot community ready: $($community.id)"
