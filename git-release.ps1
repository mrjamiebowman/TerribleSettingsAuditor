<#
.SYNOPSIS
    Tags main with a release version and pushes it, which triggers the NuGet publish workflows.

.DESCRIPTION
    Pushes main to origin, creates an annotated tag (v1.2.3) on it and pushes the tag.
    The tag must match the workflows' 'v*.*.*' trigger and their version check
    (1.2.3 or 1.2.3-suffix).

    With no -Version, the next version is worked out from the latest v* tag using -Bump
    (patch by default). With no tags yet, it starts at 0.1.0.

.EXAMPLE
    ./git-release.ps1 1.2.0

.EXAMPLE
    ./git-release.ps1 -Bump minor

.EXAMPLE
    ./git-release.ps1 1.3.0-beta.1 -DryRun
#>
[CmdletBinding()]
param(
    [Parameter(Position = 0)]
    [string]$Version,

    [ValidateSet('major', 'minor', 'patch')]
    [string]$Bump = 'patch',

    [string]$Message,

    # show what would happen without tagging or pushing
    [switch]$DryRun,

    # skip the confirmation prompt
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$Branch = 'main'
$Remote = 'origin'
$VersionPattern = '^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$'

function Invoke-Git {
    $output = & git @args
    if ($LASTEXITCODE -ne 0) {
        throw "git $($args -join ' ') failed (exit $LASTEXITCODE)."
    }
    return $output
}

Push-Location $PSScriptRoot
try {
    # --- preconditions ---
    $current = (Invoke-Git rev-parse --abbrev-ref HEAD).Trim()
    if ($current -ne $Branch) {
        throw "You are on '$current'. Switch to '$Branch' before releasing."
    }

    $dirty = Invoke-Git status --porcelain
    if ($dirty) {
        throw "The working tree has uncommitted changes. Commit or stash them first."
    }

    Write-Host "Fetching $Remote..." -ForegroundColor Cyan
    Invoke-Git fetch $Remote --tags --quiet | Out-Null

    $behind = [int](Invoke-Git rev-list --count "HEAD..$Remote/$Branch").Trim()
    if ($behind -gt 0) {
        throw "Local '$Branch' is $behind commit(s) behind $Remote/$Branch. Pull first."
    }

    # --- work out the version ---
    $latestTag = Invoke-Git tag --list 'v*.*.*' --sort=-v:refname | Select-Object -First 1

    if (-not $Version) {
        if ($latestTag -and $latestTag -match '^v(\d+)\.(\d+)\.(\d+)') {
            $major = [int]$Matches[1]; $minor = [int]$Matches[2]; $patch = [int]$Matches[3]
            switch ($Bump) {
                'major' { $major++; $minor = 0; $patch = 0 }
                'minor' { $minor++; $patch = 0 }
                'patch' { $patch++ }
            }
            $Version = "$major.$minor.$patch"
        }
        else {
            $Version = '0.1.0'
        }
    }

    $Version = $Version.TrimStart('v')
    if ($Version -notmatch $VersionPattern) {
        throw "Invalid version '$Version'. Expected 1.2.3 or 1.2.3-suffix."
    }

    $tag = "v$Version"

    if (Invoke-Git tag --list $tag) {
        throw "Tag '$tag' already exists locally."
    }
    if (Invoke-Git ls-remote --tags $Remote "refs/tags/$tag") {
        throw "Tag '$tag' already exists on $Remote."
    }

    if (-not $Message) { $Message = "Release $tag" }

    $commit = (Invoke-Git log -1 --format='%h %s').Trim()
    $ahead = [int](Invoke-Git rev-list --count "$Remote/$Branch..HEAD").Trim()

    Write-Host ''
    Write-Host "  Latest tag : $(if ($latestTag) { $latestTag } else { '(none)' })"
    Write-Host "  New tag    : $tag" -ForegroundColor Green
    Write-Host "  Commit     : $commit"
    Write-Host "  Unpushed   : $ahead commit(s) on $Branch"
    Write-Host ''

    if ($DryRun) {
        Write-Host 'Dry run: nothing tagged or pushed.' -ForegroundColor Yellow
        return
    }

    if (-not $Force) {
        $answer = Read-Host "Push $Branch and tag $tag to $Remote? This publishes the NuGet packages. [y/N]"
        if ($answer -notmatch '^(y|yes)$') {
            Write-Host 'Cancelled.' -ForegroundColor Yellow
            return
        }
    }

    # --- release ---
    Write-Host "Pushing $Branch..." -ForegroundColor Cyan
    Invoke-Git push $Remote $Branch

    Write-Host "Creating tag $tag..." -ForegroundColor Cyan
    Invoke-Git tag -a $tag -m $Message

    Write-Host "Pushing tag $tag..." -ForegroundColor Cyan
    try {
        Invoke-Git push $Remote $tag
    }
    catch {
        Write-Host "Tag push failed; removing local tag $tag." -ForegroundColor Red
        & git tag -d $tag | Out-Null
        throw
    }

    Write-Host ''
    Write-Host "Released $tag." -ForegroundColor Green
}
finally {
    Pop-Location
}
