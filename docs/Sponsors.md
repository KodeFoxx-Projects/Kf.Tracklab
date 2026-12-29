# Sponsor marks and race numbers

Choose three placements on the car and three on the helmet. Each slot can be cleared independently. The helmet wraps the front mark above the visor, the second around the back and the third over both temples. Body placements follow each model’s geometry, so a mark can move from a door to a wing when you switch cars. The number accepts 0 through 99. Single digits sit in the centre of the plate.

## Catalogue

The 154 slots include 100 new real-world choices at IDs 54–153. Spotify and Mercedes start this collection. The original Apple, Microsoft and Mac options retain IDs 0–2 with refreshed artwork. KodeFoxx and TrackLab are IDs 3 and 4. IDs 5–53 are fictional racing sponsors.

The [logo sheet](../Assets/Sponsors/Marks.svg) contains vector paths, the associated colour treatments and supplementary TrackLab stencil lettering for compact icons. The decals use only the inked shapes. Paint shows through unused space and cutouts on bodywork and helmets. Number plates retain their solid backing. Gallery buttons provide their own contrast. These racing treatments may differ from official brand lockups.

![Spotify on a striped Clio door with paint visible through the logo](media/04-sponsor.png)

## Rights and provenance

The marks identify their respective owners. These game decorations do not represent actual sponsorships or endorsements. No trademark clearance or permission to promote the game with these names is claimed. Review individual rights and brand guidelines before distribution, and replace or remove entries where necessary.

- [Simple Icons 16.41.0](https://www.npmjs.com/package/simple-icons/v/16.41.0) supplied 99 of the new paths and the Apple silhouette used by Apple and Mac. See the [project disclaimer](https://github.com/simple-icons/simple-icons/blob/16.41.0/DISCLAIMER.md). The project’s CC0 dedication does not establish a licence for every underlying brand. The selected records had no individual licence field in this package. The table links the original source metadata and any guidance listed there.
- Microsoft Corporation’s [2012 Microsoft logo](https://commons.wikimedia.org/wiki/File:Microsoft_logo_(2012).svg), credited to Microsoft Corporation and Jason Wells by Wikimedia Commons, is scaled to fit. See [Microsoft’s brand guidelines](https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks).
- The [Mercedes-Benz star](<https://commons.wikimedia.org/wiki/File:Mercedes-Benz_Star_(1969-1986,_2025-).svg>) is attributed to Mercedes-Benz on Wikimedia Commons. Its silhouette appears in silver on dark paint. Wikimedia Commons’ file descriptions do not establish trademark clearance.
- The [Mac name](https://www.apple.com/mac/) accompanies the Apple silhouette. TrackLab created its own alphabet, race numerals and fictional racing badges.

The Simple Icons npm archive was checked against its registry digest `sha512-29nOUWjDlGmcPn2IOPbYRsvDDPnQgtI3WHv2Fm/BD4eVe8rtdf+h07v4rAEco0B/jx9H3vsFjPbKZzrbzs/xbQ==`. The two Wikimedia SVG source files have SHA-256 digests `34ec1619e4a62515d67c5240fe5762ef5a1838fe67d2fb1fb0b001099cebf1db` (Microsoft) and `79ba1bd8700070d567c353cc4a9eb7dfae5316b1eb0d8ee5e0cf2002fc063dc7` (Mercedes).

## Save and rendering notes

- Preserve IDs 0–153 in [catalogue order](../Scenery/SponsorMarks.cs). An empty slot is −1. The source sheet contains IDs 0–2 followed by 54–153, eight columns of 192 × 64 pixels.
- Godot loads the [precomputed atlas](../Assets/Sponsors/Atlas.res) once per scene tree. It contains the original artwork and ten mip levels in a 1536 × 1344 RGBA8 image. Cells 154–163 hold the digits. If the atlas is missing or has the wrong size or format, the game rebuilds it in memory from the vector sheet and procedural marks. If the sheet is unavailable, the local stencil lettering and earlier badges provide a fallback.
- After editing the sheet, badge shapes or lettering, build Debug and import the assets. Run the Godot .NET editor from the project root with `--headless --path . -- --smoke --workshop-probe --bake-sponsors`. Repeat without `--bake-sponsors` to check every pixel and mip level against the sources. Commit the updated atlas with its sources.
- [CarMarkings.cs](../Scenery/CarMarkings.cs) maps each placement onto the same mesh and material as the painted part. A wing carries its decals when it comes off. [DriverHelmet.cs](../Scenery/DriverHelmet.cs) follows the shell’s profile so the marks move with the driver’s head.
- Changing a selection updates two shader uniforms. Empty placements collapse to zero-area triangles, keeping the opaque paint material and its draw count.

## Brand sources

| ID | Name | Vector file | Upstream links |
|---:|:---|:---|:---|
| 0 | Apple | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/apple.svg) | [Source](<https://www.apple.com>) |
| 1 | Microsoft | Wikimedia Commons | [Source](<https://commons.wikimedia.org/wiki/File:Microsoft_logo_(2012).svg>) |
| 2 | Mac | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/apple.svg) | [Source](<https://www.apple.com>) |
| 54 | Spotify | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/spotify.svg) | [Source](<https://developer.spotify.com/documentation/general/design-and-branding/#using-our-logo>) · [Guidance](<https://developer.spotify.com/documentation/general/design-and-branding/#using-our-logo>) |
| 55 | Mercedes | Wikimedia Commons | [Source](<https://commons.wikimedia.org/wiki/File:Mercedes-Benz_Star_(1969-1986,_2025-).svg>) |
| 56 | Ferrari | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/ferrari.svg) | [Source](<https://www.ferrari.com>) |
| 57 | McLaren | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/mclaren.svg) | [Source](<https://cars.mclaren.com>) |
| 58 | Aston Martin | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/astonmartin.svg) | [Source](<https://www.astonmartin.com>) |
| 59 | Porsche | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/porsche.svg) | [Source](<https://www.porsche.com>) |
| 60 | BMW | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/bmw.svg) | [Source](<https://bmw.com>) |
| 61 | Audi | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/audi.svg) | [Source](<https://www.audi.com/ci/en/intro/basics/rings.html>) · [Guidance](<https://www.audi.com/ci/en/intro/basics/rings.html>) |
| 62 | Ford | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/ford.svg) | [Source](<https://secure.ford.com/brochures/>) |
| 63 | Lamborghini | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/lamborghini.svg) | [Source](<https://www.lamborghini.com>) |
| 64 | Toyota | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/toyota.svg) | [Source](<https://www.toyota.com/brandguidelines/logo/>) · [Guidance](<https://www.toyota.com/brandguidelines/>) |
| 65 | Honda | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/honda.svg) | [Source](<https://www.honda.ie>) |
| 66 | Hyundai | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/hyundai.svg) | [Source](<https://www.hyundai.com>) |
| 67 | Volkswagen | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/volkswagen.svg) | [Source](<https://www.vw.com>) |
| 68 | Renault | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/renault.svg) | [Source](<https://media.renaultgroup.com>) |
| 69 | Nissan | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/nissan.svg) | [Source](<https://www.nissan.ie>) |
| 70 | Chevrolet | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/chevrolet.svg) | [Source](<https://www.chevrolet.com/content/dam/chevrolet/na/us/english/index/shopping-tools/download-catalog/02-pdf/2019-chevrolet-corvette-catalog.pdf>) |
| 71 | Tesla | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/tesla.svg) | [Source](<https://www.tesla.com/tesla-gallery>) |
| 72 | Mazda | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/mazda.svg) | [Source](<https://www.mazda.com/en/about/profile/library/>) |
| 73 | Bentley | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/bentley.svg) | [Source](<https://en.wikipedia.org/wiki/File:Bentley_logo_2.svg>) |
| 74 | Red Bull | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/redbull.svg) | [Source](<https://www.redbull.com>) |
| 75 | Shell | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/shell.svg) | [Source](<https://en.wikipedia.org/wiki/File:Shell_logo.svg>) |
| 76 | Subaru | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/subaru.svg) | [Source](<https://commons.wikimedia.org/wiki/File:Subaru_logo.svg>) |
| 77 | Volvo | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/volvo.svg) | [Source](<https://www.media.volvocars.com/global/en-gb/logos>) |
| 78 | Suzuki | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/suzuki.svg) | [Source](<https://www.suzuki.ie>) |
| 79 | Citroën | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/citroen.svg) | [Source](<https://www.stellantis.com/en/brands/citroen>) |
| 80 | Peugeot | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/peugeot.svg) | [Source](<https://www.peugeot.co.uk>) |
| 81 | Kia | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/kia.svg) | [Source](<https://www.kia.com>) |
| 82 | Fiat | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/fiat.svg) | [Source](<https://www.fcaci.com/x/FIATv15>) |
| 83 | SEAT | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/seat.svg) | [Source](<https://www.seat.es>) |
| 84 | DHL | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/dhl.svg) | [Source](<https://www.dpdhl-brands.com/dhl/en/guides/design-basics/logo-and-claim.html>) · [Guidance](<https://www.dpdhl-brands.com/dhl/en/guides/design-basics/logo-and-claim.html>) |
| 85 | FedEx | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/fedex.svg) | [Source](<https://newsroom.fedex.com>) |
| 86 | UPS | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/ups.svg) | [Source](<https://www.ups.com>) |
| 87 | Mini | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/mini.svg) | [Source](<https://mini.com>) |
| 88 | Airbus | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/airbus.svg) | [Source](<https://brand.airbus.com/en/asset-library/airbus-logo>) · [Guidance](<https://brand.airbus.com/en/asset-library/airbus-logo>) |
| 89 | Boeing | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/boeing.svg) | [Source](<https://commons.wikimedia.org/wiki/File:Boeing_full_logo.svg>) |
| 90 | Lufthansa | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/lufthansa.svg) | [Source](<https://www.lufthansa.com>) |
| 91 | Emirates | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/emirates.svg) | [Source](<https://www.emirates.com/ie/english/>) |
| 92 | KLM | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/klm.svg) | [Source](<https://www.klm.com>) |
| 93 | Ryanair | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/ryanair.svg) | [Source](<https://corporate.ryanair.com/media-centre/stock-images-gallery/#album-container-3>) |
| 94 | Adidas | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/adidas.svg) | [Source](<https://www.adidas.com>) |
| 95 | Nike | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/nike.svg) | [Source](<https://www.nike.com>) |
| 96 | Puma | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/puma.svg) | [Source](<https://us.puma.com>) |
| 97 | Under Armour | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/underarmour.svg) | [Source](<https://www.underarmour.com/en-us>) |
| 98 | New Balance | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/newbalance.svg) | [Source](<https://www.newbalance.com>) |
| 99 | Reebok | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/reebok.svg) | [Source](<https://www.reebok.com/us>) |
| 100 | Nikon | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/nikon.svg) | [Source](<https://www.nikon.com>) · [Guidance](<https://www.nikon.com/usage/group-info>) |
| 101 | Fujifilm | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/fujifilm.svg) | [Source](<https://www.fujifilm.com>) · [Guidance](<https://www.fujifilm.com/us/en/terms>) |
| 102 | Garmin | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/garmin.svg) | [Source](<https://creative.garmin.com/styleguide/logo/>) · [Guidance](<https://creative.garmin.com/styleguide/brand/>) |
| 103 | Kodak | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/kodak.svg) | [Source](<https://www.kodak.com>) · [Guidance](<https://www.kodak.com/en/company/page/site-terms>) |
| 104 | Coca-Cola | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/cocacola.svg) | [Source](<https://commons.wikimedia.org/wiki/File:Coca-Cola_logo.svg>) |
| 105 | Burger King | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/burgerking.svg) | [Source](<https://www.bk.com>) · [Guidance](<https://www.bk.com/trademarks>) |
| 106 | McDonald's | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/mcdonalds.svg) | [Source](<https://www.mcdonalds.com/gb/en-gb/newsroom.html>) |
| 107 | Starbucks | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/starbucks.svg) | [Source](<https://starbucks.com>) · [Guidance](<https://creative.starbucks.com>) |
| 108 | IKEA | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/ikea.svg) | [Source](<https://www.ikea.com>) |
| 109 | Bose | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/bose.svg) | [Source](<https://www.bose.com>) · [Guidance](<https://www.bose.com/legal/terms-of-use>) |
| 110 | Opel | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/opel.svg) | [Source](<https://www.stellantis.com/en/brands/opel>) |
| 111 | ASUS | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/asus.svg) | [Source](<https://www.asus.com>) |
| 112 | ŠKODA | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/skoda.svg) | [Source](<https://www.skoda-connect.com>) |
| 113 | 3M | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/3m.svg) | [Source](<https://www.3m.com>) |
| 114 | Samsung | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/samsung.svg) | [Source](<https://www.samsung.com/us/about-us/brand-identity/logo/>) · [Guidance](<https://www.samsung.com/us/about-us/brand-identity/logo/>) |
| 115 | Sony | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/sony.svg) | [Source](<https://www.sony.com>) |
| 116 | LG | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/lg.svg) | [Source](<https://www.lg.com/global/our-brand/brand-expression/elements/logo/index.jsp>) · [Guidance](<https://www.lg.com/global/our-brand/brand-expression/elements/logo/index.jsp>) |
| 117 | Panasonic | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/panasonic.svg) | [Source](<https://www.panasonic.com>) · [Guidance](<https://holdings.panasonic/global/terms-of-use.html>) |
| 118 | Intel | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/intel.svg) | [Source](<https://www.intel.com/content/www/us/en/newsroom/resources/press-kits-intel-overview.html>) |
| 119 | NVIDIA | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/nvidia.svg) | [Source](<https://www.nvidia.com/en-us>) |
| 120 | AMD | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/amd.svg) | [Source](<https://www.amd.com>) |
| 121 | Dell | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/dell.svg) | [Source](<https://www.dell.com>) · [Guidance](<https://brand.delltechnologies.com/logos/>) |
| 122 | HP | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/hp.svg) | [Source](<https://brandcentral.hp.com/us/en/elements/hp-logo.html>) · [Guidance](<https://brandcentral.hp.com/us/en/elements/hp-logo.html>) |
| 123 | Lenovo | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/lenovo.svg) | [Source](<https://news.lenovo.com/press-kits/>) |
| 124 | Google | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/google.svg) | [Source](<https://partnermarketinghub.withgoogle.com>) · [Guidance](<https://about.google/brand-resource-center/brand-elements/>) |
| 125 | YouTube | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/youtube.svg) | [Source](<https://www.youtube.com/howyoutubeworks/resources/brand-resources/#logos-icons-and-colors>) · [Guidance](<https://www.youtube.com/howyoutubeworks/resources/brand-resources/#logos-icons-and-colors>) |
| 126 | Netflix | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/netflix.svg) | [Source](<https://brand.netflix.com/en/assets/logos>) · [Guidance](<https://brand.netflix.com/en/assets/logos>) |
| 127 | eBay | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/ebay.svg) | [Source](<https://go.developer.ebay.com/logos>) |
| 128 | TikTok | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/tiktok.svg) | [Source](<https://tiktok.com>) |
| 129 | WhatsApp | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/whatsapp.svg) | [Source](<https://about.meta.com/brand/resources/whatsapp/whatsapp-brand>) · [Guidance](<https://about.meta.com/brand/resources/whatsapp/whatsapp-brand>) |
| 130 | Instagram | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/instagram.svg) | [Source](<https://about.meta.com/brand/resources/instagram>) · [Guidance](<https://about.meta.com/brand/resources/instagram>) |
| 131 | Facebook | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/facebook.svg) | [Source](<https://about.meta.com/brand/resources/facebook/logo>) · [Guidance](<https://about.meta.com/brand/resources/facebook/logo>) |
| 132 | Zoom | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/zoom.svg) | [Source](<https://brand.zoom.us/media-library/>) · [Guidance](<https://brand.zoom.us/usage-legal/>) |
| 133 | Shopify | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/shopify.svg) | [Source](<https://www.shopify.com/brand-assets>) · [Guidance](<https://www.shopify.com/brand-assets>) |
| 134 | Visa | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/visa.svg) | [Source](<https://merchantsignageeu.visa.com/product.asp?dptID=696>) |
| 135 | MasterCard | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/mastercard.svg) | [Source](<https://www.mastercard.com/brandcenter/us/en/download-artwork.html>) · [Guidance](<https://www.mastercard.com/brandcenter/us/en/brand-requirements/mastercard.html>) |
| 136 | PayPal | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/paypal.svg) | [Source](<https://www.paypal.com/us>) · [Guidance](<https://newsroom.paypal-corp.com/media-resources>) |
| 137 | Revolut | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/revolut.svg) | [Source](<https://developer.revolut.com/docs/resources/marketing-assets-guidelines/marketing-guidelines>) |
| 138 | American Express | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/americanexpress.svg) | [Source](<https://commons.wikimedia.org/wiki/File:American_Express_logo_(2018).svg>) |
| 139 | Wise | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/wise.svg) | [Source](<https://wise.design/foundations/logo>) · [Guidance](<https://wise.design/foundations/logo>) |
| 140 | Airbnb | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/airbnb.svg) | [Source](<https://www.airbnb.com>) |
| 141 | Booking.com | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/bookingdotcom.svg) | [Source](<https://www.bookingholdings.com/media-room>) · [Guidance](<https://www.bookingholdings.com/media-room>) |
| 142 | Uber | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/uber.svg) | [Source](<https://assets.uber.com/d/k4nuxdZ8MC7E/logos/collection/151>) · [Guidance](<https://assets.uber.com/d/k4nuxdZ8MC7E/user-guide#/user-guide/terms-of-use>) |
| 143 | Lyft | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/lyft.svg) | [Source](<https://www.lyft.com/press>) |
| 144 | Vodafone | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/vodafone.svg) | [Source](<https://web.vodafone.com.eg>) |
| 145 | Orange | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/orange.svg) | [Source](<https://brand.orange.com>) · [Guidance](<https://system.design.orange.com/0c1af118d/p/494474-guidelines>) |
| 146 | Verizon | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/verizon.svg) | [Source](<https://www.verizondigitalmedia.com/about/logo-usage/>) |
| 147 | Telefónica | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/telefonica.svg) | [Source](<https://commons.wikimedia.org/wiki/File:Telef%C3%B3nica_2021_logo.svg>) |
| 148 | Bosch | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/bosch.svg) | [Source](<https://www.bosch.de>) |
| 149 | Motorola | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/motorola.svg) | [Source](<https://motorola-global-portal-de.custhelp.com>) |
| 150 | Siemens | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/siemens.svg) | [Source](<https://siemens.com>) |
| 151 | Cisco | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/cisco.svg) | [Source](<https://www.cisco.com>) |
| 152 | Nokia | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/nokia.svg) | [Source](<https://www.nokia.com>) |
| 153 | Xiaomi | [Simple Icons](https://github.com/simple-icons/simple-icons/blob/16.41.0/icons/xiaomi.svg) | [Source](<https://www.mi.com/global>) |
