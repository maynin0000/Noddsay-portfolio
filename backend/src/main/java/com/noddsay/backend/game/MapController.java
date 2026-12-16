package com.noddsay.backend.game;
import org.springframework.web.bind.annotation.*;
@RestController
@RequestMapping("/api/v1/maps")
public class MapController {
    private final LocalMapCatalog catalog;
    public MapController(LocalMapCatalog catalog) { this.catalog=catalog; }
    @GetMapping Object list() { return catalog.list(); }
    @GetMapping("/{id}") Object current(@PathVariable String id) { return catalog.get(id); }
}
