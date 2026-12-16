package com.noddsay.backend.game;

import com.noddsay.backend.auth.AuthDtos.Principal;
import org.springframework.security.core.annotation.AuthenticationPrincipal;
import org.springframework.web.bind.annotation.*;

@RestController
public class CharacterController {
    private final CharacterCatalog catalog;
    public CharacterController(CharacterCatalog catalog) { this.catalog = catalog; }
    @GetMapping("/api/v1/characters")
    Object list(@AuthenticationPrincipal Principal principal) { return catalog.list(principal); }
}
