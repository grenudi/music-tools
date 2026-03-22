# Bash completion for music-tools
# Source this file or add to ~/.bashrc:  source /path/to/completions/music-convert.bash

_music_tools_complete() {
    local cur prev
    _init_completion 2>/dev/null || {
        cur="${COMP_WORDS[COMP_CWORD]}"
        prev="${COMP_WORDS[COMP_CWORD-1]}"
    }

    local opts="--input -i
                --populate-metadata -m
                --tag-opus
                --acoustid-key -k
                --dry-run -n
                --parallel -p
                --keep-originals
                --skip-conversion
                --rename-template -r
                --rename-only
                --help -h"

    case "$prev" in
        --input|-i)
            _filedir -d
            return ;;
        --parallel|-p)
            COMPREPLY=( $(compgen -W "1 2 4 8 16" -- "$cur") )
            return ;;
        --acoustid-key|-k)
            return ;;  # free-form API key
        --rename-template|-r)
            # Offer common templates as suggestions
            local templates=(
                '"{track}. {artist} - {title}"'
                '"{artist} - {title} ({year})"'
                '"{track}. {title}"'
                '"{artist} - {title}"'
                '"{track}. {artist} - {title} ({year})"'
            )
            COMPREPLY=( $(compgen -W "${templates[*]}" -- "$cur") )
            return ;;
    esac

    if [[ "$cur" == -* ]]; then
        COMPREPLY=( $(compgen -W "$opts" -- "$cur") )
    fi
}

complete -F _music_tools_complete music-tools
complete -F _music_tools_complete music-tools-linux-x64
complete -F _music_tools_complete music-tools-linux-arm64
complete -F _music_tools_complete music-tools-osx-x64
complete -F _music_tools_complete music-tools-osx-arm64
