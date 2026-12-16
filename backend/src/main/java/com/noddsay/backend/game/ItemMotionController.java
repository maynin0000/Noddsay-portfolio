package com.noddsay.backend.game;

import org.springframework.web.bind.annotation.*;

@RestController
public class ItemMotionController {
    private final ItemMotionCatalog catalog;
    public ItemMotionController(ItemMotionCatalog catalog) { this.catalog = catalog; }
    @GetMapping("/api/v1/items") Object items() { return catalog.items(); }
    @GetMapping("/api/v1/motions") Object motions() { return catalog.motions(); }
}
