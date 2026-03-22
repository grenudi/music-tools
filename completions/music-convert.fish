# Fish completion for music-tools
# Install: cp music-convert.fish ~/.config/fish/completions/music-tools.fish

set -l cmd music-tools

complete -c $cmd -s i -l input \
    -r -F -a "(__fish_complete_directories)" \
    -d "Root folder to scan for FLAC/DSD"

complete -c $cmd -s m -l populate-metadata \
    -d "Populate tags via AcousticID + MusicBrainz"

complete -c $cmd -l tag-opus \
    -d "Also tag existing .opus files (needs -m)"

complete -c $cmd -s k -l acoustid-key \
    -r -d "AcousticID API key (or ACOUSTID_API_KEY env)"

complete -c $cmd -s n -l dry-run \
    -d "Preview without modifying files"

complete -c $cmd -s p -l parallel \
    -r -a "1 2 4 8 16" \
    -d "Parallel ffmpeg jobs (default: nproc/2)"

complete -c $cmd -l keep-originals \
    -d "Keep source FLAC/DSD after conversion"

complete -c $cmd -l skip-conversion \
    -d "Skip FLAC/DSD→MP3 step; work on existing files"

complete -c $cmd -s r -l rename-template \
    -r -a '"{track}. {artist} - {title}" "{artist} - {title} ({year})" "{track}. {title}" "{artist} - {title}"' \
    -d "Rename files using a {token} template"

complete -c $cmd -l rename-only \
    -d "Rename using existing embedded tags (no conversion/network)"

complete -c $cmd -s h -l help \
    -d "Show help"
