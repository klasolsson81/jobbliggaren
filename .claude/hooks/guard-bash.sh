#!/usr/bin/env bash
# PreToolUse guard for the Bash and PowerShell tools. Exit 2 blocks the command.
# It complements the deny list in settings.json, which matches from the start of a command
# only. It catches mistakes; it is not a security boundary. Tests: guard-bash.test.sh.
set -u

cmd=$(jq -er '.tool_input.command // ""' 2>/dev/null) || {
  echo "[guard] Could not read the hook input (is jq installed?). Command blocked." >&2
  exit 2
}
[ -n "$cmd" ] || exit 0

# The body of a heredoc is text and not commands, unless a shell reads it.
cmd=$(printf '%s\n' "$cmd" | tr -d '\r' | awk '
  end != "" { line = $0; sub(/^\t+/, "", line); if (line == end) end = ""; else if (shell) print; next }
  { print }
  match($0, /<<-?[ \t]*["\047]?[A-Za-z_][A-Za-z0-9_]*/) {
    end = substr($0, RSTART, RLENGTH); gsub(/[^A-Za-z0-9_]/, "", end)
    shell = ($0 ~ /(^|[;&|( \t\/])(ba|z|da)?sh([ \t]|$)/)
  }')

# One line per command position: newlines and separators start a new command.
# `bare` drops quoted text, so a commit message or a remote ssh command does not match.
# `flat` unquotes text without separators, so rm -rf "/" still matches.
bare=$(printf '%s' "$cmd" | tr '\r\n' ';;' | sed -E "s/'[^']*'/Q/g; s/\"[^\"]*\"/Q/g")
flat=$(printf '%s' "$cmd" | tr '\r\n' ';;' |
  sed -E "s/'([^';&|]*)'/\1/g; s/\"([^\";&|]*)\"/\1/g; s/'[^']*'/Q/g; s/\"[^\"]*\"/Q/g")

block() {
  echo "[guard] Blocked: $1. If it is really needed, Klas runs it himself in a terminal." >&2
  exit 2
}
has() { printf '%s' "$1" | grep -qiE -- "$2"; }

start='(^|[;&|({])[[:space:]]*((timeout([[:space:]]+(-[^[:space:]]+|[0-9.]+[smhd]?))+|env|nohup|time|command|xargs([[:space:]]+-[^[:space:]]+)*)[[:space:]]+)*'
end='([[:space:];&|)}]|$)'

# The root, a drive, the home folder, the user folders, Windows or the main copy itself,
# with or without a trailing slash or star. A path below those is ordinary work.
home='(~|\$HOME|\$\{HOME\}|\$env:USERPROFILE)'
drive='(/[a-z]|[a-z]:)'
target="(/|$home|$drive|$drive[\\\\/]+(Users([\\\\/]+[^\\\\/[:space:]]+)?|Windows|Program Files|DOTNET-UTB([\\\\/]+JobbPilot)?))[\\\\/]*(\\*|\\.\\*)?"

has "$flat" "${start}rm[[:space:]]([^;&|]*[[:space:]])?(-[a-z]*r|--recursive)([^;&|]*)[[:space:]]${target}${end}" \
  && block "recursive delete of a root, home or project folder"
if has "$flat" "${start}(Remove-Item|ri|rm|del|erase|rd|rmdir)[[:space:]][^;&|]*${end}" \
  && has "$flat" "(Remove-Item|ri|rm|del|erase|rd|rmdir)[[:space:]][^;&|]*(-r[a-z]*|/s)${end}" \
  && has "$flat" "(Remove-Item|ri|rm|del|erase|rd|rmdir)[[:space:]]([^;&|]*[[:space:]])?${target}${end}"; then
  block "recursive delete of a root, home or project folder"
fi

has "$bare" "${start}sudo[[:space:]]" && block "sudo"
has "$bare" "${start}chmod[[:space:]]+(-[a-z]+[[:space:]]+)?0?777" && block "chmod 777"
has "$bare" "${start}dd[[:space:]]([^;&|]*[[:space:]])?(if|of)=" && block "dd"
has "$bare" "${start}(Format-Volume|Clear-Disk|Initialize-Disk|diskpart)" && block "disk formatting"

has "$bare" "(curl|wget)[^;|]*\|[[:space:]]*(sudo[[:space:]]+)?(ba|z)?sh${end}" \
  && block "downloading a script straight into a shell"
has "$bare" "(iwr|irm|curl|wget|Invoke-WebRequest|Invoke-RestMethod|DownloadString)[^;]*\|[[:space:]]*(iex|Invoke-Expression)${end}" \
  && block "downloading a script straight into a shell"
has "$bare" "(iex|Invoke-Expression)[^;|]*(iwr|irm|Invoke-WebRequest|Invoke-RestMethod|DownloadString)" \
  && block "downloading a script straight into a shell"

git="${start}git([[:space:]]+(-C|-c)[[:space:]]+[^[:space:]]+)*[[:space:]]+"
has "$bare" "${git}push([[:space:]][^;&|]*)?[[:space:]](--force|--force-with-lease(=[^[:space:]]*)?|-[a-z]*f[a-z]*|\+[^[:space:]]+)${end}" \
  && block "force push"
has "$bare" "${git}reset[[:space:]][^;&|]*--hard[[:space:]]+(origin|upstream)/" && block "hard reset to a remote branch"
has "$bare" "${git}clean[[:space:]]+[^;&|]*-[a-z]*f" && ! has "$bare" "${git}clean[[:space:]]+[^;&|]*(-[a-z]*n|--dry-run)" \
  && block "git clean -f"
has "$bare" "${start}(rm|mv|cp|tee|Remove-Item|Set-Content|Out-File)[[:space:]][^;&|]*\.git[\\\\/]hooks" \
  && block "changing the git hooks"
has "$bare" ">[[:space:]]*[^;&|[:space:]]*\.git[\\\\/]hooks" && block "changing the git hooks"

has "$bare" "dotnet[[:space:]]+ef[[:space:]]+database[[:space:]]+drop" && block "dropping the database"
has "$bare" "terraform[[:space:]]+([^;&|]*[[:space:]])?destroy${end}" && block "terraform destroy"

exit 0
